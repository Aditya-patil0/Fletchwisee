# Workers

ASP.NET Core (.NET 8) `BackgroundService`s in `backend/src/JobAlert.Workers/`, using EF Core with Npgsql for all database work. They are registered only when `Workers:Enabled` is true.

**Implementation status:** W0 has migrations and statements A to F. W1, W2 and W3 are done.

## Architecture

```
Job boards of the companies, then Adzuna, JSearch, Bright Data, Google Jobs
                  |
             [W1 FETCH] --> jobs, job_roles, fetch_runs, companies
                  |
                  +--> notification_schedule (pending + user's time)        QUEUE 1
                            | claim (every 1 min)
                       [W2 PREPARE] --> email_deliveries (ready) + user_job_deliveries   QUEUE 2
                                          | claim (SKIP LOCKED, every 150 s)
                                     [W3 SEND] --> email provider --> sent / retry / failed

[W0 STARTUP RECOVERY] runs once, first: migrations + repairs stuck rows in both queues
```

| # | Worker | Class | Type | Runs | Job |
|---|--------|-------|------|------|-----|
| W0 | Startup recovery | `Recovery/StartupRecoveryService` | `IHostedService` one-shot | Once at start, before the others | Migrate and repair stuck rows |
| W1 | Fetch | `Fetch/FetchWorker` | `BackgroundService` | Checks every minute, fetches at 3 slot times | Jobs in, role matches stored, slots planned |
| W2 | Prepare | `Prepare/PrepareWorker` | `BackgroundService` | Every 1 minute | Match jobs to each due user, create the email record |
| W3 | Send | `Send/SendWorker` | `BackgroundService` | Every 150 seconds (2.5 min), batch after batch until nothing is due | Send via Brevo SMTP, retry, record the result |
| W4 | Billing expiry | `Billing/BillingExpiryWorker` | `BackgroundService` | Every hour | Ends paid plans whose period is over (see below) |
| W5 | Payment receipts | `Billing/ReceiptWorker` | `BackgroundService` | Every minute | Emails a receipt for each new captured payment (see below) |
| W6 | Data cleanup | `Housekeeping/CleanupWorker` | `BackgroundService` | Once a day, first run 10 minutes after start | Deletes rows past their keep period (see below) |
| W7 | Health monitor | `Alerts/MonitorWorker` | `BackgroundService` | Every 5 minutes, first 2 minutes after start | Emails the admins when something breaks, and a daily report (see below) |

Workers never call each other. They only read and write tables.

Registration order (in `ServiceCollectionExtensions.AddJobAlertWorkers`): recovery, then W1, W2, W3. Hosted services start in registration order and recovery is awaited first. If recovery throws, the app fails to start.

## Configuration

| Section | Keys |
|---------|------|
| `Workers` | `Enabled` |
| `Fetch` | `SlotTimes` (06:00, 12:00, 17:00; empty means these), `TimeZone` Asia/Kolkata, `CheckIntervalSec` 60, `Concurrency` 5, `DelayMs` 150, `TimeoutSec` 20, `Retries` 3, `BackoffBaseMs` 500, `MaxLatenessHours` 2, `RetryFailedRunAfterMinutes` 15, `MaxRunsPerSlot` 3, `OrphanRunAfterMinutes` 60, `FirstFetchHours` 24, `FailureFlagThreshold` 5, `UpsertBatchSize` 200 |
| `Greenhouse` | `BaseUrl` (https://boards-api.greenhouse.io/v1/boards), `UserAgent`, `DescriptionMaxChars` 20000. All job boards read `TimeoutSec`, `Retries` and `BackoffBaseMs` from `Fetch`, and share `UserAgent` and `DescriptionMaxChars` |
| `JobApis` | `TimeoutSec` 60, `Retries` 2, `BackoffBaseMs` 3000, `DelayMs` 2600 (pause between two searches of one API), `StopAfterFailures` 3, `AlertAfterRuns` 3. Technical values only: the keys, the switches and what is searched are in the database, and admins change them in the app |
| `Prepare` | `IntervalSec` 60, `BatchSize` 50, `CutoffHours` 48, `MaxJobsPerEmail` 40, `MaxAttempts` 3, `BackoffMinutes` [1, 5, 15], `SendWhenNoJobs` true |
| `Send` | `IntervalSec` 150, `BatchSize` 20, `RatePerSec` 10, `MaxAttempts` 5, `BackoffMinutes` [1, 5, 15, 30, 60] (last value repeats), `DailyLimit` 300, `MaxAgeHours` 3 |
| `Email` | `Provider` (Brevo), `FromAddress`, `FromName`, `MessageIdDomain`, `Smtp`: `Host` smtp-relay.brevo.com, `Port` 587, `SecureSocketOptions` StartTls, `Username`, `Password` (SMTP key), `TimeoutSec` 30. Secrets come from `Email__Smtp__Username` and `Email__Smtp__Password` |
| `Cleanup` | `IntervalHours` 24, `BatchSize` 2000, `ClosedJobDays` 30, `EmailDays` 180, `FetchRunDays` 90, `AuditDays` 365, `WebhookEventDays` 90, `AdminAlertDays` 90, `OtpHours` 24, `OtpFlagMinutes` 15 (keep equal to `Otp:FlagMinutes`). 0 or less keeps that table forever |
| `Monitor` | `IntervalMinutes` 5, `GraceMinutes` 30, `FetchStuckMinutes` 60, `BacklogMinutes` 30, `FailedEmailThreshold` 10, `FailedPaymentThreshold` 5, `ApiErrorThreshold` 5, `ApiErrorWindowMinutes` 15, `DailyReportTime` 21:00 (in `Fetch:TimeZone`) |
| `Recovery` | `StuckAfterMinutes` 15, `StaleAfterHours` 3, `OrphanRunAfterHours` 1, `MaxAttempts` 3 (schedule rows), `EmailMaxAttempts` 5 (stuck emails, keep equal to `Send:MaxAttempts`) |

Options classes: `FetchOptions`, `PrepareOptions`, `SendOptions`, `RecoveryOptions`, `CleanupOptions`, `MonitorOptions`. The original plan names the recovery keys `StuckMinutes` and `StaleHours`; the repo keeps `StuckAfterMinutes` and `StaleAfterHours`.

## W0: Startup recovery

| # | Action | Rule | Status |
|---|--------|------|--------|
| 1 | Apply EF Core migrations | `Database.MigrateAsync()` | done |
| A | Stuck schedule rows, attempts left | `processing`, `locked_at` older than 15 min, attempts < 3 goes to `pending` (keep `next_run_at`) | done |
| B | Stuck schedule rows, attempts used | same, attempts >= 3 goes to `failed` | done |
| C | Stale schedule rows | `pending` with `next_run_at` older than 3 h goes to `idle`, `next_run_at` NULL | done |
| D | Stuck emails | `sending`, `locked_at` older than 15 min: attempts < `EmailMaxAttempts` (5) goes to `ready`, due now; attempts >= 5 goes to `failed` and that delivery's `user_job_deliveries` rows are deleted | done |
| E | Stale emails | `ready` with `queued_at` older than 3 h goes to `failed`, jobs released (a late "morning" email is worse than none). Runs after D, so a stuck email that is also stale fails | done |
| F | Orphan fetch runs | `fetch_runs` `running` older than 1 h goes to `failed` (`finished_at` stays empty, so W1 retries that slot at once) | done |

**A, B and D also run while the app runs** (`Recovery/StuckWorkRepair`): W2 runs A and B, and W3 runs D, before each of their runs. After a quick restart the rows are not 15 minutes old yet, so the startup step alone would leave them stuck until the next restart.

Run A to F in one transaction, in that order. Log one summary line with all counts. All statements are idempotent, so two instances starting together are safe. Use set-based `ExecuteUpdateAsync` and `ExecuteDeleteAsync`; `DateTimeOffset.UtcNow` translates to the database's `now()`.

## W1: Fetch worker

**Trigger.** A `PeriodicTimer` wakes every minute and asks: is a slot due that has no completed or running run today? This survives restarts: if the app was down at 06:00 and starts at 06:20, it still runs the morning fetch, up to `MaxLatenessHours`.

**Single-instance guard.** `pg_try_advisory_lock(<key>)` held for the run. It is session-level, so open the connection (`Database.OpenConnectionAsync()`) and keep it open for the whole run, and release with `pg_advisory_unlock` on the same connection. If the lock is not free, skip.

| Step | Action |
|------|--------|
| 1 | Insert `fetch_runs` (`running`, slot) |
| 2 | Load companies with a board `WHERE is_active = true`. Only the kinds of boards that are switched on (`job_apis`) |
| 3 | Per company, up to 5 in parallel, 100 to 200 ms between request starts, 20 s timeout, up to 3 retries with exponential backoff on 429 and 5xx: `IJobSource.GetJobsAsync(company)`, see [Job boards](#job-boards) |
| 4 | Upsert jobs: `INSERT ... ON CONFLICT (company_id, external_id) DO UPDATE SET last_seen_at = now(), is_active = true` (raw SQL, in batches) |
| 5 | Mark vanished jobs: `UPDATE jobs SET is_active=false WHERE company_id=@c AND last_seen_at < @runStartedAt`, only if that company's fetch succeeded |
| 6 | Update the company: success sets `last_fetch_status='ok'`, `consecutive_failures=0`; failure sets `last_error` and increments `consecutive_failures`. At 5, flag for admin review |
| 7 | In the same transaction as step 4: insert `job_roles` for the new jobs (matched by id, so back-dated old jobs are matched too) with the keyword match below. A known job whose title changed loses its old matches and is matched again |
| 8 | Ask the [job search APIs](#job-search-apis), then close the run: `finished_at`, status `success`, `partial` (a company or an API had a problem) or `failed` (every company and every API failed), plus totals |
| 9 | Plan the slot (only if the run is `success` or `partial`) |

Step 7, store role matches, once per job and title. It is not left to the end of the run, because a run that stops in between would leave jobs that are never matched:

```sql
INSERT INTO job_roles (job_id, role_id)
SELECT j.id, r.id
FROM jobs j
CROSS JOIN roles r
CROSS JOIN LATERAL unnest(r.title_keywords) kw
WHERE j.id = ANY(@newJobIds)
  AND r.is_active
  AND j.title_tsv @@ phraseto_tsquery('english', kw)
ON CONFLICT DO NOTHING;
```

Step 9, plan the slot:

```sql
UPDATE notification_schedule ns
SET status='pending',
    next_run_at = GREATEST(now(), ((now() AT TIME ZONE u.timezone)::date + ns.local_time) AT TIME ZONE u.timezone),
    attempts = 0, locked_at = NULL, updated_at = now()
FROM users u
WHERE u.id = ns.user_id
  AND ns.slot_type = @slot AND ns.is_enabled
  AND ns.status IN ('idle','failed')
  AND u.is_active AND u.alerts_enabled AND u.onboarding_completed AND u.unsubscribed_at IS NULL;
```

`GREATEST(now(), ...)` means that if the fetch finishes after a user's chosen time, they get the email straight away rather than a skipped slot. "Today" is the user's own date (`now() AT TIME ZONE u.timezone`), so users in other time zones get the right day. The plan limit `plans.max_slots_per_day` is enforced when the API saves the slots (`is_enabled`); W1 does not check it.

**As built** (`Fetch/FetchWorker` timer, `Fetch/FetchProcessor` the run, `Fetch/SlotScheduler` the due check, `JobAlert.Infrastructure/Jobs/GreenhouseJobSource` the client):

- **Due check.** Time comes from the database (`now() AT TIME ZONE Fetch:TimeZone`). A slot is due from its time until `MaxLatenessHours` later. It is blocked by a `success` or `partial` run today, by a `running` run younger than `OrphanRunAfterMinutes`, by `MaxRunsPerSlot` failed runs, and for `RetryFailedRunAfterMinutes` after a failed one. The earliest due slot runs, one per tick.
- **Lock.** The lock key is `FetchProcessor.AdvisoryLockKey`. After getting it the processor fails any run still `running` (nobody else holds the lock, so it is orphaned), then checks again that the slot is still due.
- **Parallel fetch, sequential write.** Up to `Concurrency` companies are fetched at once with `DelayMs` between starts; the DbContext is used by one company at a time as results arrive.
- **Upsert.** One `INSERT ... SELECT FROM unnest(...) ON CONFLICT DO UPDATE ... RETURNING (xmax = 0)` per batch of `UpsertBatchSize`; the flag tells new rows from refreshed ones. `first_seen_at` and `posted_at` are kept on update. The statement returns the ids of the rows it inserted, and those ids feed step 7, with the ids of the jobs whose title changed.
- **Old jobs are not "new".** `first_seen_at` is `now()` for a job posted within `FirstFetchHours` (or with a future date), and the job's own `posted_at` when it is older. W2 and the "new since last email" logic read `first_seen_at`, so a company's back catalogue, whether it arrives on the first fetch or the second, is stored but never emailed. A job with no posted date is skipped on a company's first fetch (its age is unknown) and stored as new on later ones. A failed first fetch leaves `last_fetched_at` empty.
- **Greenhouse.** `GET {BaseUrl}/{slug}/jobs?content=true`, one call per company (a big board is several MB). `posted_at` is `first_published`, else `updated_at`. The description is decoded and stripped to plain text, cut to `DescriptionMaxChars`. `work_mode` is guessed from the location and title (hybrid, remote, onsite, or unknown when they do not say it). For a remote job `RemoteRegions` reads where it is open to: "Remote - US" is US, "Remote, APAC" is the countries of that region, "Remote" is anywhere. A place it does not know is stored as `ZZ` and shown only to users who chose that city. Jobs without an id, title or http(s) link are skipped. 429, 5xx, timeouts and connection errors are retried `Retries` times with backoff (and `Retry-After`); 404 and other 4xx are not. NUL characters (which Postgres cannot store) are removed from text fields, and the HTML-to-text regexes have a 1 s timeout so odd markup cannot hang a run.
- **Admin alert.** `Alerts/AdminAlerts` emails every active admin, through the same `IEmailSender`, when a problem starts: once in the run where a company reaches `FailureFlagThreshold` failures in a row (not again while it keeps failing), when every company failed, and when a run stops with an error. One email per run, with the details, what to do and a link to `/admin` (layout: [Email templates](#email-templates-w3-step-3)). Without `Email:FromAddress`, or without an active admin, the alert is only logged; it never stops the run. Alerts are not counted in `Send:DailyLimit`. The health page shows the same problems for as long as they last.
- **Configuration binding.** `FetchOptions.SlotTimes` has no default items on purpose, because .NET configuration binding adds config items to an existing array and would double the list.
- **Role keyword edits.** The matching SQL is `JobAlert.Infrastructure/Jobs/JobRoleMatcher`: `MatchJobsAsync` for the jobs of a run, `RebuildRoleAsync` for one role and the jobs first seen since a date. The admin roles API calls the second one when an admin changes a role's keywords or active switch, so the matches of the last 48 hours follow the edit at once (see [backend-architecture.md](backend-architecture.md#endpoints)).
- **Companies.** Admins now add companies through `POST /api/admin/companies`; the next fetch run picks up an active one. No SQL needed.

### Job boards

`Infrastructure/Jobs/Boards`. `JobBoards` is the `IJobSource`; it hands each company to the `IJobBoard` of its `ats_type`. None needs a key, and each has its own switch under Settings.

| Board | One company is | How it is read |
|---|---|---|
| Greenhouse | slug | one call, with descriptions |
| Lever | slug, case-sensitive | one call: `GET api.lever.co/v0/postings/{slug}?mode=json` |
| Ashby | slug | one call: `GET api.ashbyhq.com/posting-api/job-board/{slug}?includeCompensation=true`. Jobs that are not listed are left out |
| SmartRecruiters | company id | `GET api.smartrecruiters.com/v1/companies/{id}/postings`, 100 a page, then one call per job for the details |
| Workday | host, tenant, site | `POST https://{host}/wday/cxs/{tenant}/{site}/jobs`, 20 a page, one page at a time with a short pause, then one call per job for the details. At most 2,000 jobs, which is also where Workday's own count stops |

- **Details.** SmartRecruiters and Workday give the description only per job, and a big company lists thousands. So the details are read only for jobs that are new (or have a new title) and whose title matches a role: at most 60 per company and run, 6 at once. The rest follow in the next runs. Jobs of these two boards that match no role are not stored.
- **Closing jobs.** The same rule as Greenhouse: a job that is not in the list any more is closed. A stored job that is still listed but was not read again is in `JobSourceResult.StillOpen` and stays open. If one page of the list fails, the whole company counts as failed, so nothing is closed by mistake.
- **Told to slow down (429).** Workday refuses an address that asks too fast. No more calls are made for that company in this run, and the jobs read so far are stored. The list is then not whole (`JobSourceResult.IsWholeList`), so only jobs not seen for 14 days are closed. If the first page or every detail is refused, the company counts as failed.
- **SmartRecruiters does not say** that a company does not exist; it answers with an empty list. The board check of the admins therefore says "not found" for a company without jobs.
- **Workday hosts** must be `*.wd<number>.myworkdayjobs.com`; no other host is ever called.

**Found by itself.** After the searches, `Fetch/FoundBoards` looks at every link to apply of the jobs the APIs found, also those that match no role: `boards.greenhouse.io`, `job-boards.greenhouse.io`, `jobs.lever.co`, `jobs.ashbyhq.com`, `jobs.smartrecruiters.com` and `*.myworkdayjobs.com`. The company is added with that board, or gets it if it had none, and the next run reads the board. A company keeps the board it has, unless that failed `FailureFlagThreshold` times in a row. A company that an admin switched off stays off. Jobs with a link to a board that is read, or whose company is off, are not stored from the API, whatever name the API gives the company. When a board is read for the first time, the jobs the APIs had stored for that company are closed, and the board's own rows replace them; a job that was already emailed can then be emailed once more.

### Job search APIs

Keys, limits and costs of each source: [job-sources.md](job-sources.md).

`Fetch/JobApiFetch`, called by `FetchProcessor` after the boards, in the same run and under the same lock. There is no extra worker, and W2 and W3 do not know where a job came from.

| API | Code | One search is | Gives |
|---|---|---|---|
| Adzuna | `AdzunaApi` | a search word in a country | up to 50 jobs, with the start of the description |
| JSearch (RapidAPI, `/search-v2`) | `JSearchApi` | "data analyst jobs in India" | about 10 jobs, full description |
| Google Jobs (SerpApi) | `GoogleJobsApi` | "data analyst jobs in India" | about 10 jobs, full description, link to apply |
| Bright Data | `BrightDataApi` | the same Google Jobs search, through Bright Data's SERP API (`POST https://ub.api.brightdata.com/request` with a zone, by default `serp_api1`) | about 10 jobs, description, links to apply |

- **Settings.** Keys, switches, searches per run and what is searched are rows of `job_apis` and `job_search_settings`, read at the start of every run, so a change by an admin counts from the next fetch. An API that is off or has no key is skipped.
- **Taking turns.** The list of searches is every search word with every place (14 words in 8 countries is 112 for Adzuna). A run makes `calls_per_run` of them and stores where it stopped (`next_position`), so the next run goes on there. With the first values Adzuna gets through its list in 5 runs, Bright Data in 2, Google Jobs in 35 and JSearch in 70.
- **Monthly limit.** Before each search `JobApiBudget` counts the call in `job_api_calls` (month in UTC). When `monthly_limit` is reached, the API is skipped for the rest of the run, with the status `limit` and "Monthly limit reached". That is no failure: the run is not `partial` and nobody is emailed. Retries count as calls, and an API never tries again past its limit. The Test button counts too.
- **One filter: our roles.** A job is kept when its title matches the keywords of an active role, the same phrase search that fills `job_roles` (`JobRoleMatcher.TitlesWithRoleAsync`). There is no filter for level, skills, salary or excluded words here.
- **The same job twice.** The APIs have different ids for one job, so ours is made from the title and the city, and companies are compared without "Pvt", "Ltd", "Inc" and the like. A job found by two APIs is one row; the longer description stays, and Google Jobs is asked last so that its link to apply wins.
- **Companies.** An unknown company is added with `ats_type` `api` and the type Other, whose jobs every user can get; an admin can give it a type or switch it off in the Catalog. A company with a job board that is read gets no jobs from the APIs, because the board is complete and tells when a job is gone. A company that is switched off stays off.
- **New or old.** A job posted within `max_age_days` counts as new when it is first found, so it is emailed; an older one is stored with its posted date.
- **Closing jobs.** A search does not say that a job is filled. An API job is closed when no search found it for `keep_days`. Jobs of a board are closed the same way while that kind of board is switched off.
- **Problems.** 429, 5xx, timeouts and connection errors are retried `Retries` times. A refused key (401, 403) or a used-up limit (429 after the retries) stops that API for this run, and so do `StopAfterFailures` failed searches in a row; the other sources go on. The search is made again next time, unless the API did not understand it. An API whose every search failed in `AlertAfterRuns` runs in a row is emailed to the admins, once.
- **Keys** are part of the address or a header, so the HTTP client logs nothing, follows no redirects, and keys are taken out of every error text.
- **Job sources are never named** to users: not in the emails (by decision of the owner, 21 December 2026, and a test checks every template for the names) and not in the app (23 December 2026; the dashboard API does not send a job's source). Adzuna's terms ask to name "The Adzuna API" where its jobs are shown; the owner decided against it. Only the admin pages name the sources.

### How W1 runs, in short

1. **Start.** With `Workers:Enabled=true` the app starts W0 (migrations, repairs; it also fails `fetch_runs` stuck in `running`), then W1.
2. **Trigger.** W1 wakes at startup and then every `Fetch:CheckIntervalSec` (60 s). Each wake-up only asks `SlotScheduler` "is a slot due?". There is no separate slot worker: the timer, the due check and the run all belong to W1. Most wake-ups find nothing due and do nothing.
3. **Due.** A slot (morning 06:00, afternoon 12:00, evening 17:00 in `Fetch:TimeZone`) is due from its time until `MaxLatenessHours` later, unless it already succeeded today, is running, or has failed `MaxRunsPerSlot` times.
4. **Run.** Take the advisory lock, then: create the `fetch_runs` row, load active companies, read the job board of each (5 at a time), upsert jobs, deactivate vanished jobs, update each company, store `job_roles` for new jobs, ask the job search APIs, close the run (`success`, `partial` or `failed`), and plan the slot (`notification_schedule` to `pending`). Release the lock.
5. **Hand-off.** W1 only writes tables. W2 reads the `pending` rows; W3 sends what W2 prepares.

### Changing, adding and testing slots

- **Change the times.** Edit `Fetch:SlotTimes` (`HH:mm`, exactly 3 values: morning, afternoon, evening) in `appsettings.json` or with `Fetch__SlotTimes__0` to `__2`. No code change.
- **Add a fourth slot.** Not just config. Add the name to `SlotScheduler.SlotTypes`, and write a migration, because the CHECK constraints on `fetch_runs`, `notification_schedule` and `email_deliveries` only allow morning, afternoon and evening. Also review `plans.max_slots_per_day` (1 to 3) and the email templates.
- **Run now.** Admins use "Run the … fetch again" on a failed run in Health (`POST /api/admin/fetch-runs`). It runs `FetchProcessor.RunSlotAsync` in the background through `Fetch/ManualFetch`, with the same advisory lock, and plans the slot when it ends. It is allowed once the slot's time has passed today, while the slot has no successful run today and nothing is fetching, also after `MaxRunsPerSlot` or `MaxLatenessHours`; then users get that slot's email late rather than not at all. Only where the workers run. For a local test you can also set all three times to `00:00` and `Fetch__MaxLatenessHours=24`, so every slot is due at once.
- **Run it locally without Docker (Podman).** Testcontainers cannot reach Podman on Windows here, so start Postgres yourself, for example `podman run -d --name fletchwisee-pg -e POSTGRES_USER=app -e POSTGRES_PASSWORD=change-me -e POSTGRES_DB=jobalert -p 55432:5432 postgres:16`. If `localhost` does not reach the container, use the Podman VM's address (`wsl -d podman-machine-default -- ip -4 -o addr show eth0`). Start the API with `Workers__Enabled=true` and `ConnectionStrings__Default` set; migrations run at startup. Insert a company (`INSERT INTO companies (name, ats_slug, company_type_id) VALUES ('Stripe','stripe',2)`) and watch `fetch_runs`, `jobs` and `job_roles`. For the tests set `TEST_POSTGRES_CONNECTION` (see [CLAUDE.md](../.claude/CLAUDE.md)).
- **What a first run looks like.** Stripe's first fetch stores all 728 jobs, but only the 7 posted in the last 24 hours count as new (`jobs_new` 7; the other 721 are back-dated). The next run stores nothing new, and later runs add only jobs that appeared since.

**First fetch for a new company:** store everything, but back-date `first_seen_at` to `posted_at` for jobs older than `FirstFetchHours`, so onboarding a company never floods users. (Earlier the first fetch kept only the last 24 hours and the second inserted the rest as new, which would have emailed the whole board one slot later.) Caveat: a job posted 24 to 48 hours ago is stored as already old but can still fall inside W2's 48-hour window.

| Failure | Handling |
|---------|----------|
| One company fails | Record it and continue. Never stops the run |
| All companies fail | The admins get an email. The run is `failed` and the slot is not planned, unless a job search API worked: then it is `partial` and the alerts go out |
| A job search API fails | Run `partial`. The other sources are not affected; see [Job search APIs](#job-search-apis) |
| Crash mid-run | W0 statement F marks the run failed, and the next minute's check retries the slot |

## W2: Prepare worker

**Trigger.** Once at startup, then every `Prepare:IntervalSec` (60 s). It then runs batch after batch until no row is due.

**On-demand rows.** A Premium user's `on_demand` row (set to pending by `POST /api/me/alerts/now`, never by W1) is claimed and prepared like any slot: the same new-jobs rule, the email's `slot_type` is `on_demand`, and the unique (user, slot, day) key allows one a day. One that failed does not count: asking again deletes it and prepares a new one. The jobs it sends are not sent again by a later slot. W3 writes it as "your on-demand jobs" and "... for your on-demand alert".

**Data access.** EF Core LINQ only, no raw SQL. Each query loads what the whole batch needs, so the number of queries does not grow with the number of users.

**Claim (Queue 1).** In one transaction:

1. Read the ids of up to `BatchSize` (50) rows that are `pending` and due, oldest first.
2. `ExecuteUpdateAsync` sets those that are still `pending` to `processing`, with `locked_at = now()` and `attempts + 1`. PostgreSQL locks each row and checks the status again, so with several workers each row goes to only one of them. If another worker took them all, start again at 1.
3. Read back the rows with `locked_at = now()`. In PostgreSQL `now()` is the start of the transaction, so these are exactly the rows this transaction updated.

This replaces `FOR UPDATE SKIP LOCKED`, which EF Core cannot express. The difference: a second worker waits a moment for the first one's claim instead of skipping its rows.

**Prepare the batch** (`PrepareProcessor`):

| Step | Action |
|------|--------|
| 1 | Load the active jobs of the last `CutoffHours` (48) that match at least one role, without the description. The batches of a run share this list. It is loaded again only when a claimed row became due after the list was loaded, because W1 may then have stored new jobs |
| 2 | Load each row's user, plan and filters, then the roles and company types. Users who are inactive, unsubscribed or have paused alerts are left out |
| 3 | Load which of these jobs each user already got (`user_job_deliveries`) |
| 4 | Match each user with the recent jobs in memory, newest first. Count all matches, then apply the plan limit (free keeps 3) |
| 5 | Leave out emails that already exist for the same user, slot and day |
| 6 | One transaction: insert `email_deliveries` (`ready`, due at once, `plan_code`, `job_count`, `total_matches`), insert `user_job_deliveries` with `position`, set all the schedule rows to `idle` |

**Which jobs match.** All of these must hold:

- The job has one of the user's roles (`job_roles`), and its company one of the user's company types, or the type Other (nobody has said yet what it is).
- It is active, its company is not switched off, and it was first seen in the last 48 hours.
- The user did not get it yet. The primary key of `user_job_deliveries` guarantees that no job is sent twice. A job that was stored late, that fits only since the user changed their preferences, or that was over the plan limit is still sent, as long as it is recent.
- Work mode: one the user chose, if they chose any. A job that does not say it (`unknown`) counts for Hybrid and Onsite, not for Remote only.
- Location: contains one of the user's cities, if they chose any. Only the part before the comma counts, because the user's "Pune, Maharashtra" is "Pune, India" on a job board. `PlaceNames` (Infrastructure/Jobs) adds the other names of a city (Bengaluru and Bangalore) and, for a whole state such as "Karnataka", its larger cities. A remote job does not need the city, but it must be open to the user's country (`jobs.remote_countries`): the country of their phone number, or India if they gave none. This holds also when they chose no city.
- The title contains none of the excluded words, as whole words (`ExcludedWords`): "intern" does not leave out "International".
- An email has at most `MaxJobsPerEmail` (40) jobs, also on a paid plan, because Gmail cuts an email off at 102 KB and the unsubscribe link is at the end. The jobs that do not fit stay new for the next email.

The salary filter is not applied, because `jobs` has no salary. `experience_years` and `skills` are not used either.

**Other rules**

- **No jobs:** with `Prepare:SendWhenNoJobs` (default true) an email without jobs is prepared (`job_count` 0, `total_matches` 0), so the user knows the alert ran: "No new jobs this time". It is unique by user, slot and day like any other, so a slot that was already prepared today is not doubled. With the option off, no email, and the row goes to `idle`. Either way the row goes to `idle`. The log line counts these as "N without jobs".
- **Already prepared:** the unique key `(user_id, slot_type, local_date)` keeps the first email, and the row goes to `idle`. If another worker adds the email between steps 5 and 6, the insert fails and the retry finds it.
- **`local_date`** is the day the slot was planned for, in the user's timezone, even if the worker runs after midnight. An unknown `users.timezone` counts as Asia/Kolkata and logs a warning, so the user still gets the email.
- **Two due slots of one user** are prepared one after the other, so the second does not repeat the jobs of the first.

| Failure | Handling |
|---------|----------|
| Preparing a batch fails | Nothing is saved. The rows are tried again one by one, so one bad row does not hold up the others. A batch of one row is not tried twice |
| One row fails | Back to `pending` with `next_run_at = now() + BackoffMinutes[attempts - 1]` (1, 5, 15 min) and `last_error`. After `MaxAttempts` (3): `failed`, until W1 plans it again |
| Host shutdown, or the recent jobs cannot be loaded | Unfinished rows go back to `pending` and get their attempt back |
| Crash mid-claim | Statements A and B, at the next start or the first W2 run after 15 minutes |

**Speed.** A batch of 50 users takes about 0.4 s with 4 jobs per email, so less than 1.5 minutes for 10,000 users due at the same time. Most of the time goes into saving the job links, so it grows with the number of jobs: about 6.5 s when every user gets around 770 jobs, which only happens when nobody on a plan without a limit has had the last 48 hours of jobs yet. Measured on a laptop with 60,000 jobs (2,900 of them recent) and 1.2 million past deliveries.

Do not match users against `jobs` in the database, one user at a time. PostgreSQL then reads every job ever stored for the user's roles, which took about 15 s per batch.

**Code.** `Prepare/PrepareWorker` (timer only), `Prepare/PrepareProcessor` (one batch, testable), `Backoff` (retry delays, shared with W3).

## W3: Send worker

**Trigger.** Once at startup, then every `Send:IntervalSec` (150 s). A run sends batches of `BatchSize` until one comes back short (nothing more is due, or the daily cap is used), throttled to `RatePerSec`. It also stops after a batch in which every email got a passing error, because the provider is down; the next run tries again. (Earlier a run sent one batch, at most 480 emails an hour, so with many users the rest was dropped after `MaxAgeHours`.)

**Daily cap.** Brevo's free plan allows 300 emails a day. Before each run the worker counts rows with `sent_at` in the last 24 hours (rolling, because the provider's reset time is not confirmed) and claims at most `DailyLimit - sent`. Rows over the cap stay `ready` and use no attempt. When not all fit, emails with jobs go before "no new jobs" emails, and paid plans before free. The admin health page warns (`daily-limit-low`) as soon as the alert times of all users add up to more emails a day than `DailyLimit`; raise the plan at the provider, then `Send__DailyLimit`. If `Email:FromAddress` or `Email:MessageIdDomain` is empty, or `App:PublicUrl` is not a web address (every email needs a working unsubscribe link), the worker logs a warning and claims nothing.

Claim (Queue 2), `LIMIT` is `min(BatchSize, remaining quota)`:

```sql
UPDATE email_deliveries SET status='sending', locked_at=now(), attempts=attempts+1
WHERE id IN (SELECT id FROM email_deliveries
             WHERE status='ready' AND next_attempt_at <= now()
             ORDER BY (total_matches = 0), (plan_code = 'free'), next_attempt_at LIMIT 20 FOR UPDATE SKIP LOCKED)
RETURNING id;
```

**Accepted is accepted.** Once the server has the email, nothing may make it look unsent: the send itself is not cancelled when the app stops (`Email:Smtp:TimeoutSec` limits it), and an error while hanging up is ignored.

**Stopping.** A normal stop gives the rest of the batch back to `ready` with its attempt, so the next start sends it at once. After a crash, statement D does it in the first run after 15 minutes.

| Step | Action |
|------|--------|
| 1 | Load the delivery, its jobs (`user_job_deliveries` joined to `jobs`, ordered by `position`) and the user |
| 2 | Pre-send checks: if the user is missing, deactivated, unsubscribed or has paused alerts, or the email was queued more than `MaxAgeHours` (3) ago, or it should have jobs (`job_count` or `total_matches` above 0) but has none: mark `failed` with the reason and release the jobs. An email prepared without jobs (`SendWhenNoJobs`) is sent with the "no new jobs" template (`empty.html`) |
| 3 | Render the template by `plan_code` (free: 3 jobs plus "total_matches - job_count more, upgrade"; pro and premium: full list). Every email has an unsubscribe link in its footer (`{App:PublicUrl}/unsubscribe?token=…`) and the `List-Unsubscribe` and `List-Unsubscribe-Post: List-Unsubscribe=One-Click` headers pointing at `POST /api/unsubscribe` (RFC 8058, required by Gmail and Yahoo for bulk senders). The token is from `UnsubscribeLinks` (Infrastructure/Email). There are no preferences, upgrade or on-demand links yet. An unknown `plan_code` is a permanent failure |
| 4 | Build the Message-ID, then send via `IEmailSender` (`SmtpEmailSender`, MailKit). Message-ID = `SHA-256("deliveryId\|userId\|slotType\|localDate")` in hex, as `<hash@Email:MessageIdDomain>` (`MessageIdFactory`). It is the same on every retry |
| 5a | Accepted: `sent`, `provider_message_id` (the Message-ID, without angle brackets), `sent_at` |
| 5b | Transient error (connection, timeout, login, 4xx, other 5xx) and attempts left: `ready`, `next_attempt_at = now() + BackoffMinutes[attempts - 1]`, error saved. A retry can never run before the next 150 s run |
| 5c | Permanent error (recipient rejected with a 5xx) or `MaxAttempts` (5) used: `failed`, delete this delivery's `user_job_deliveries` rows so the jobs go out at the next slot, the admin sees it on the health page |

The bounce and complaint webhook is an API endpoint, not a worker (`POST /api/webhooks/brevo`, `BrevoEvents`). A hard bounce, `invalid_email` or `blocked` sets the `sent` email to `bounced`; a spam complaint sets it to `complained` and sets `users.unsubscribed_at`; Brevo's own `unsubscribed` event unsubscribes too. The email is found by `provider_message_id`; a complaint or unsubscribe whose Message-ID is unknown still unsubscribes the user by address. `hard_bounce` and `invalid_email` also pause the user's alerts (`users.alerts_enabled`), because sending to a dead address every day harms our sender reputation; switching alerts on in the dashboard tries again. `blocked` does not, because it can be a problem on our side. Soft bounces, deliveries, opens and clicks are ignored.

**Duplicate safety.** If the app crashes after the provider accepted the email but before step 5a, the retry could send twice. A duplicate is the lesser evil. The Message-ID is the same on the retry. Host shutdown mid-send puts the row back to `ready` and gives the attempt back.

**Brevo notes.** SMTP login is the account email or an `ID@smtp-brevo.com` address, never the relay host name. The sending domain must be authenticated (SPF, DKIM, DMARC). It is not confirmed yet that the relay keeps our Message-ID, which the webhook uses to find the email: check it in the first real webhook call. If Brevo sends its own id instead, bounces are only logged, while complaints still unsubscribe by address.

**Setting up the webhook in Brevo.** Set `Email__WebhookKey` to a random secret (`openssl rand -hex 24`). In Brevo, under Transactional, Settings, Webhooks, add `{App:PublicUrl}/api/webhooks/brevo?key=<the secret>` for the events hard bounce, invalid email, blocked, spam and unsubscribed. Brevo does not sign its calls, so the key in the address is the only proof; keep it secret, and change it in both places if it leaks. Without a key the endpoint answers 404.

**Code.** `Send/SendWorker` (timer only), `Send/SendProcessor` (one run, testable), `Send/MessageIdFactory`, `JobAlert.Infrastructure/Email/SmtpEmailSender` and `SmtpErrorMapper`, `JobAlert.Core/Email/IEmailSender`.

## W4: Billing expiry

Every hour `BillingExpiryWorker` runs `SubscriptionExpiry` (Infrastructure/Billing), in its own scope, catching all exceptions. It sets a subscription to `expired` and the user back to Free (`PlanChanger`, which also switches off alert times the Free plan does not allow) when its paid period has ended. Plans come from payment pages and never renew, so it makes no call to Razorpay.

## W5: Payment receipts

Every minute `ReceiptWorker` runs `PaymentReceipts` in its own scope, catching all exceptions. It reads up to 50 captured payments that have a user, no `receipt_sent_at`, and were stored in the last 2 days, oldest first, with the user, plan and subscription in one query. For each it claims the receipt (an EF Core `ExecuteUpdate` that sets `receipt_sent_at` only where it is still null), then sends one email in the style of the job alerts (`NoticeEmail`, badge the plan's name): a confetti picture (`/email/confetti.gif`, a GIF because mail apps do not run animation code), "Congratulations, {name}!", the bill, the plan, a receipt number (`FW-yyyyMMdd-` and the end of the payment id), the Razorpay payment id, paid on, paid with (UPI, card and so on, from the stored webhook), active till and next payment (only while AutoPay is on), a note that AutoPay is on, a button to `/dashboard` and a link to `/legal/contact` (`App:PublicUrl`). **GST.** With `Billing:Gstin` set the bill shows the taxable value and CGST 9% + SGST 9%, or IGST 18% when the user's city is in another state than `Billing:State`, with "Billed by" `Billing:LegalName`, the GSTIN and `Billing:Address` (`GstSplit` in Core: prices include GST). Without a GSTIN it shows only the total. It is a receipt, not a numbered tax invoice. The email never names a job source. A busy provider (`Transient`) releases the claim, so the next run tries again; a rejected email is not tried again. A crash between the claim and the send loses that receipt rather than risking a second one. It sends nothing while `Email:FromAddress` or `Email:MessageIdDomain` is empty. Receipts are not counted in `Send:DailyLimit` and have no unsubscribe link, because they are not alerts. A payment left for review gets no receipt.
After the receipts, the same worker runs `PaymentFailureNotices`: one email for each `failed` payment that has a user and no `failure_notice_sent_at`, claimed like a receipt, at most one an hour per user (the others are marked sent without an email). It says the payment did not go through, the reason Razorpay gave, that nothing was charged and the plan is unchanged, and a button to `/dashboard/plan` to try again with the same email.


## W6: Data cleanup

`CleanupWorker` waits 10 minutes after start, then runs `DataCleanup` every `Cleanup:IntervalHours` in its own scope, catching all exceptions. Each table is deleted with EF Core `ExecuteDelete` in batches of `BatchSize`, oldest ids first, until a batch comes back short, so a large backlog never holds long locks.

| Table | Deleted when | Kept by default |
|---|---|---|
| `jobs` | closed (`is_active` false) and `last_seen_at` older than `ClosedJobDays`, and no user saved or applied to it (`user_jobs`). Its `job_roles` and `user_job_deliveries` rows go with it (cascade) | 30 days |
| `email_deliveries` | `queued_at` older than `EmailDays` and the status is final (sent, failed, bounced, complained). Its `user_job_deliveries` go with it | 180 days |
| `fetch_runs` | `started_at` older than `FetchRunDays` and not running | 90 days |
| `audit_log` | `created_at` older than `AuditDays` | 365 days |
| `webhook_events` | `received_at` older than `WebhookEventDays` | 90 days |
| `admin_alerts` | `sent_at` older than `AdminAlertDays` | 90 days |
| `otp_challenges` | `expires_at` older than `OtpHours`, and not unlocking any more (`verified_at` empty, or older than `OtpFlagMinutes`). Ended codes are kept this long because the "5 codes an hour" limit counts them. See [Confirmation codes](backend-architecture.md#confirmation-codes-otp) | 24 hours |

Each run also clears `before_json` and `after_json` of activity entries about users who do not exist any more, so no name or email of a deleted account stays.

After the jobs, companies that a job search API brought and that have no job left are deleted too, if they are switched on and still have the type Other, so what an admin decided about a company stays.

Never deleted: users, payments, subscriptions, plans, companies with a board, roles, open jobs, and saved or applied jobs. Deleting the "already emailed" rows is safe because the prepare worker only looks at jobs first seen in the last `Prepare:CutoffHours` (48). Insights and Health read at most 30 days. The cut-off uses the app clock; a few seconds do not matter here. Several instances may run it at once: a second run finds nothing to delete. A run that deletes anything logs one line with the counts.

## W7: Health monitor

`MonitorWorker` waits 2 minutes after start, then runs `HealthMonitor` every `Monitor:IntervalMinutes` in its own scope, catching all exceptions. Each problem goes to every active admin through `AdminAlerts` (the same email the fetch worker uses).

| Check | Problem when | Emailed at most |
|---|---|---|
| Missed fetch | a slot's time plus `GraceMinutes` has passed today and no run for that slot started today | once per slot and day |
| Stuck fetch | a run is still `running` after `FetchStuckMinutes` | once per run |
| Prepare late | `notification_schedule` rows `pending` with `next_run_at` older than `BacklogMinutes` | once an hour |
| Send late | `email_deliveries` `ready` with `next_attempt_at` older than `BacklogMinutes` (also when `Send:DailyLimit` is reached) | once an hour |
| Emails failing | `FailedEmailThreshold` or more emails queued in the last hour are failed, bounced or complained | once an hour |
| API errors | `ApiErrorThreshold` or more requests ended in 500 or above within `ApiErrorWindowMinutes`; the email lists the latest five | once an hour |
| Payments failing | `FailedPaymentThreshold` (5) or more `failed` payments in the last hour, or a failed payment that matched no user | once an hour (spike), once per payment (unmatched) |

**Once per problem.** Each problem has a key (`fetch-missed:morning:2026-12-14`, `send-late:2026-12-14T09`). The monitor stores the key in `admin_alerts` before it sends; the unique index means a second server or a restart never sends it again. When the email reached no admin (the provider is down, email is not set up, or there is no admin), the key is deleted again, so the next check retries it instead of losing the alert. Company failures and failed runs are already emailed by the fetch worker and are not repeated.

**Daily report.** The first check after `DailyReportTime` (21:00, after the evening slot) sends one report, key `daily-report:<date>`. `HealthMonitor` reads the numbers and `Alerts/DailyReport` writes the email. First the result (green "All clear today", or red with each problem), then four totals (new users, emails, new jobs, payments), a card for each slot with its fetch (new and checked jobs, failed companies) and its emails, the on-demand emails, alert times marked failed, failing companies, API errors today, and the alerts sent today. Counts of zero waiting, failed or bounced emails are left out. A "fetch did not run" alert reads "Ran later" once that slot worked, and is then no problem any more; otherwise "Still open". Any other alert of the day counts as a problem. The subject is "all clear" or the number of problems and their names. A missing report means the backend or its email is down.

**API errors.** `ApiErrorMiddleware` (in `JobAlert.Api/Monitoring`) records every request that throws or answers 500 or above in `ApiErrorLog`, a singleton that keeps the last day (at most 1000). It is per server and lost on restart, and it is read only where the workers run (`Workers:Enabled`). `/health` and `/api/health` are not recorded, so a flood of health checks while the database is down cannot send "The API is failing". Nor are a request that is itself wrong (a body that is too large gets its 413 here) and a 503, with which the API says that payments or sign-in are not set up.

**Clock.** Uses the app clock (`TimeProvider`) and `Fetch:TimeZone` for the day; the checks work in minutes.

**Not covered.** A server that is completely down cannot email; use an outside uptime monitor on `/api/health`, which answers 503 when the database is unreachable. Without `Email:FromAddress`, `Email:MessageIdDomain` or an admin, problems are only logged.

## Email templates (W3 step 3)

`IEmailTemplateRenderer` (Core) with `EmailTemplateRenderer` (Workers/Send) fills one of `free.html`, `pro.html`, `premium.html` (embedded resources in `Send/Templates/`). Each job is rendered with `job-row.html` and injected as `{{JobsHtml}}`. Plain `{{Token}}` replacement, single pass, all values HTML-encoded, only http(s) links kept. A plain-text body is produced too. An unknown `plan_code` throws `ArgumentException` (treat as a permanent failure). The free template hides the "+N more" block when `total_matches` equals the jobs shown. Colours: background gradient #1a0b24 to #24102e.

| Plan | Content |
|------|---------|
| free | Jobs shown (3) and a "+N more" box with a "See plans" button to `{App:PublicUrl}/dashboard/plan` (`{{PlansUrl}}`). N is the real number of matching jobs the plan hides, never an invented one |
| pro | Full list, up to 40 jobs. If more matched: "+N more" with a link to `{App:PublicUrl}/dashboard/jobs` (`{{JobsUrl}}`) |
| premium | Stats (jobs, companies) and the list like pro |
| any, no jobs | `empty.html`: "No new jobs this time", the same for every plan. Only a free email has the note about upgrading, with the "See plans" button |

Every email ends with "This is an automated email from Fletchwisee. Please do not reply to this message." The footer also has the unsubscribe link (`{{UnsubscribeUrl}}`, the same in the plain-text body). Links to preferences, upgrade and on-demand fetch will come with those features.

**Admin emails and receipts.** Every email that is not a job alert is built with `Send/NoticeEmail`: the page is `notice.html` (same colours, a solid badge ADMIN or RECEIPT instead of the plan), and the blocks (headline, numbers, status cards, rows, text, button, footer) are added in code, because their number changes. It encodes every text and keeps only http(s) links, so callers pass plain text. Use it for a new kind of email instead of writing HTML. Each also has a plain-text body. These emails have no unsubscribe link, because they are not alerts to users.

## Cross-cutting rules

| Topic | Decision |
|-------|----------|
| Data access | EF Core with Npgsql for all DB work. One `AppDbContext`, created per loop iteration from `IServiceScopeFactory`. Never hold one for the life of a worker |
| Multiple instances | W1 uses the advisory lock. W0 is safe because its SQL is idempotent, W2 because its claim checks the status again, W3 through `SKIP LOCKED` |
| Time | All timestamps UTC. Use the DB's `now()` in SQL, never the app clock. Convert user times with `users.timezone` |
| Errors | Each loop iteration catches all exceptions, so one bad row never kills the worker |
| Shutdown | Honour the cancellation token. Finish or release in-flight rows. W0 cleans up whatever remains |
| Cancellation | Pass the `CancellationToken` to every EF call. Set a command timeout (about 30 s) for worker queries |
| Logging | Structured (Serilog planned). Each iteration logs counts (claimed, sent, skipped, failed) and duration |
| Observability | `/health` endpoint. `fetch_runs` and `email_deliveries` already give the stats |

## Which EF feature for which task

| Task | Approach |
|------|----------|
| Simple reads and writes (companies, fetch_runs, users) | LINQ with `SaveChangesAsync` |
| Set-based updates (plan slots, mark vanished jobs, recovery) | `ExecuteUpdateAsync` / `ExecuteDeleteAsync`, or `ExecuteSqlInterpolatedAsync` for joins such as the slot-plan `UPDATE ... FROM users` |
| Job upsert (`ON CONFLICT DO UPDATE`) | Raw SQL via `ExecuteSqlRawAsync` with parameters, in batches |
| Queue 1 claim (W2) | `ExecuteUpdateAsync` in a transaction, see [W2](#w2-prepare-worker) |
| Queue 2 claim (W3, `FOR UPDATE SKIP LOCKED ... RETURNING`) | `Database.SqlQuery<long>` with parameters |
| Role matching into `job_roles` (`unnest`, `phraseto_tsquery`) | Raw SQL through the DbContext |
| Matching (W2) | LINQ with `AsNoTracking()` for the data of the whole batch, then matching in memory |
| Email records and job links (W2) | One transaction: `AddRange`, `SaveChangesAsync`, `ExecuteUpdateAsync`, `CommitAsync` |

If `EnableRetryOnFailure()` is ever enabled, wrap manual transactions in `Database.CreateExecutionStrategy().ExecuteAsync(...)`.

## Test plan (xUnit + Testcontainers PostgreSQL)

Do not use the EF in-memory provider: it ignores `SKIP LOCKED`, partial indexes and PostgreSQL types.

| Worker | Key tests |
|--------|-----------|
| W0 | Stuck and stale scenarios for schedule rows, stuck and stale emails, orphan fetch run; idempotent when run twice; runs before the workers |
| W1 | Upsert does not duplicate; vanished jobs set inactive; one failing company does not stop the run; `job_roles` created; slot plan converts timezones; `GREATEST(now())` when late; inactive users not planned; catch-up after a restart; advisory lock blocks a second instance |
| W2 | Matching (role, company type, filters, excluded words); never repeats a job; sends jobs that were stored late or fit after a preference change; one job list per run; unknown timezone; free limit of 3 with correct `total_matches`; no jobs means no email; unique-key violation handled; a bad row does not stop the others; retry and giving up; two slots of one user; timezones; shutdown gives rows back; states, old city names and whole excluded words (`PlaceNamesTests`); the most jobs in one email; two workers never claim the same row (`PrepareProcessorTests`, needs Docker) |
| W3 | Free vs pro template; automated-mail line present; retry and backoff; 5th failure releases the jobs; permanent error fails at once; pre-send unsubscribe and inactive checks; the unsubscribe link and header; idle without `App:PublicUrl`; stale email dropped; daily cap and who goes first; a run sends every batch; an accepted email stays accepted (`SmtpEmailSenderTests`, with a small mail server in the test); the longest email fits Gmail; two processors never claim the same row; provider faked via `IEmailSender` (`SendProcessorTests`, needs Docker) |
| Job boards | Each board against an example of its answers, pages, which details are read, how many and how many at once, failures, the board in a link (`JobBoardTests`); jobs that are only listed stay open (`FetchProcessorTests`); boards found in links, switches per board (`JobApiFetchTests`) |
| Job search APIs | The four clients against recorded forms of answers, retries, a refused key, no key in an error text (`JobSearchApiTests`); taking turns, the role filter, new companies, companies with a board or switched off, one job from two APIs, stopping, closing old jobs, run status, first values, the monthly limit (`JobApiFetchTests`, needs Docker). Not tested against the real services, which need an account |
| End to end | Done (`EndToEndTests`, needs Docker): a fake Greenhouse with two companies and a fake email sender. Fetch, prepare and send for four users: a pro and a free user get their emails (all six jobs, and three of six with "+3 more"), an unsubscribed user is never planned, a user without a matching job gets nothing. Then the next run of the same slot sends nothing again |

## Build order

| Phase | Work | Output | Status |
|-------|------|--------|--------|
| 1 | Schema changes plus migrations (`email_deliveries` columns, `job_roles`) | DB ready | done |
| 2 | `IJobSource`, the Greenhouse client, W1 steps 1 to 8 | Jobs and `job_roles` populate | done |
| 3 | W1 step 9 plus the slot-time logic | Schedule rows go `pending` | done |
| 4 | W2 (match, limits, transaction) | `email_deliveries` created | done |
| 5 | W3 with `IEmailSender`, `SmtpEmailSender` (Brevo) and `SendProcessor` | Emails sent | done in code; needs a real Brevo smoke test |
| 6 | W0 recovery D to F | Crash-safe | done (A to F) |
| 7 | Unsubscribe link and endpoint, bounce and complaint webhook, `/health`, an end-to-end test, a docker-compose run | v1 complete | all done in code; a real Brevo check is still to do |

## Main risks

| Risk | Mitigation |
|------|------------|
| Duplicate email after a crash between send and mark-sent | Provider idempotency key, the unique delivery key, and accepting a rare duplicate over a lost email |
| Jobs marked delivered but never sent | Release `user_job_deliveries` rows when an email fails or is dropped |
| Role keyword edits leave `job_roles` stale | Done: the admin roles API rebuilds the matches of the last 48 h when a role is saved |
| Email deliverability (spam folder) | SPF, DKIM, DMARC, leave the SES sandbox, and test early |
| Slow startup because of migrations | Fine for v1. Later, run migrations as a separate deploy step |
