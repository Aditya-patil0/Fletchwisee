# Workers

ASP.NET Core (.NET 8) `BackgroundService`s in `backend/src/JobAlert.Workers/`, using EF Core with Npgsql for all database work. They are registered only when `Workers:Enabled` is true.

**Implementation status:** W0 has migrations and statements A, B, C and F. D and E are planned. W1 and W3 are done. W2 is a documented stub; its full behaviour is also written as XML comments on the class.

## Architecture

```
Greenhouse --> [W1 FETCH] --> jobs, job_roles, fetch_runs, companies
                  |
                  +--> notification_schedule (pending + user's time)        QUEUE 1
                            | claim (SKIP LOCKED, every 1 min)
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
| W3 | Send | `Send/SendWorker` | `BackgroundService` | Every 150 seconds (2.5 min), one batch per run | Send via Brevo SMTP, retry, record the result |
| W4 | Housekeeping | not created | `BackgroundService` | Daily, later, not v1 | Expire subscriptions, trim logs |

Workers never call each other. They only read and write tables.

Registration order (in `ServiceCollectionExtensions.AddJobAlertWorkers`): recovery, then W1, W2, W3. Hosted services start in registration order and recovery is awaited first. If recovery throws, the app fails to start.

## Configuration

| Section | Keys |
|---------|------|
| `Workers` | `Enabled` |
| `Fetch` | `SlotTimes` (06:00, 12:00, 17:00; empty means these), `TimeZone` Asia/Kolkata, `CheckIntervalSec` 60, `Concurrency` 5, `DelayMs` 150, `TimeoutSec` 20, `Retries` 3, `BackoffBaseMs` 500, `MaxLatenessHours` 2, `RetryFailedRunAfterMinutes` 15, `MaxRunsPerSlot` 3, `OrphanRunAfterMinutes` 60, `FirstFetchHours` 24, `FailureFlagThreshold` 5, `UpsertBatchSize` 200 |
| `Greenhouse` | `BaseUrl` (https://boards-api.greenhouse.io/v1/boards), `UserAgent`, `DescriptionMaxChars` 20000. The client reads `TimeoutSec`, `Retries` and `BackoffBaseMs` from `Fetch` |
| `Prepare` | `IntervalSec` 60, `BatchSize` 50, `CutoffHours` 48, `MaxAttempts` 3, `BackoffMinutes` [1, 5, 15] |
| `Send` | `IntervalSec` 150, `BatchSize` 20, `RatePerSec` 10, `MaxAttempts` 5, `BackoffMinutes` [1, 5, 15, 30, 60] (last value repeats), `DailyLimit` 300, `MaxAgeHours` 3 |
| `Email` | `Provider` (Brevo), `FromAddress`, `FromName`, `MessageIdDomain`, `Smtp`: `Host` smtp-relay.brevo.com, `Port` 587, `SecureSocketOptions` StartTls, `Username`, `Password` (SMTP key), `TimeoutSec` 30. Secrets come from `Email__Smtp__Username` and `Email__Smtp__Password` |
| `Recovery` | `StuckAfterMinutes` 15, `StaleAfterHours` 3, `OrphanRunAfterHours` 1, `MaxAttempts` 3 |

**Known mismatch:** recovery statement D (not written yet) judges stuck emails with `Recovery:MaxAttempts` (3), but `Send:MaxAttempts` is now 5. Align them when D is implemented.

Options classes: `FetchOptions`, `PrepareOptions`, `SendOptions`, `RecoveryOptions`. The original plan names the recovery keys `StuckMinutes` and `StaleHours`; the repo keeps `StuckAfterMinutes` and `StaleAfterHours`.

## W0: Startup recovery

| # | Action | Rule | Status |
|---|--------|------|--------|
| 1 | Apply EF Core migrations | `Database.MigrateAsync()` | done |
| A | Stuck schedule rows, attempts left | `processing`, `locked_at` older than 15 min, attempts < 3 goes to `pending` (keep `next_run_at`) | done |
| B | Stuck schedule rows, attempts used | same, attempts >= 3 goes to `failed` | done |
| C | Stale schedule rows | `pending` with `next_run_at` older than 3 h goes to `idle`, `next_run_at` NULL | done |
| D | Stuck emails | `sending`, `locked_at` older than 15 min: attempts < 3 goes to `ready`; attempts >= 3 goes to `failed` and that delivery's `user_job_deliveries` rows are deleted | planned |
| E | Stale emails | `ready` with `queued_at` older than 3 h goes to `failed`, jobs released (a late "morning" email is worse than none) | planned |
| F | Orphan fetch runs | `fetch_runs` `running` older than 1 h goes to `failed` (`finished_at` stays empty, so W1 retries that slot at once) | done |

Run A to F in one transaction, in that order. Log one summary line with all counts. All statements are idempotent, so two instances starting together are safe. Use set-based `ExecuteUpdateAsync` and `ExecuteDeleteAsync`; `DateTimeOffset.UtcNow` translates to the database's `now()`.

## W1: Fetch worker

**Trigger.** A `PeriodicTimer` wakes every minute and asks: is a slot due that has no completed or running run today? This survives restarts: if the app was down at 06:00 and starts at 06:20, it still runs the morning fetch, up to `MaxLatenessHours`.

**Single-instance guard.** `pg_try_advisory_lock(<key>)` held for the run. It is session-level, so open the connection (`Database.OpenConnectionAsync()`) and keep it open for the whole run, and release with `pg_advisory_unlock` on the same connection. If the lock is not free, skip.

| Step | Action |
|------|--------|
| 1 | Insert `fetch_runs` (`running`, slot) |
| 2 | Load companies `WHERE is_active = true` |
| 3 | Per company, up to 5 in parallel, 100 to 200 ms between request starts, 20 s timeout, up to 3 retries with exponential backoff on 429 and 5xx: `IJobSource.GetJobsAsync(company)` (Greenhouse implementation) |
| 4 | Upsert jobs: `INSERT ... ON CONFLICT (company_id, external_id) DO UPDATE SET last_seen_at = now(), is_active = true` (raw SQL, in batches) |
| 5 | Mark vanished jobs: `UPDATE jobs SET is_active=false WHERE company_id=@c AND last_seen_at < @runStartedAt`, only if that company's fetch succeeded |
| 6 | Update the company: success sets `last_fetch_status='ok'`, `consecutive_failures=0`; failure sets `last_error` and increments `consecutive_failures`. At 5, flag for admin review |
| 7 | After all companies: insert `job_roles` for the jobs this run inserted (matched by id, so back-dated old jobs are matched too) with the keyword match below |
| 8 | Close the run: `finished_at`, status `success`, `partial` (some companies failed) or `failed` (all failed), plus totals |
| 9 | Plan the slot (only if the run is `success` or `partial`) |

Step 7, store role matches once per job:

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
- **Upsert.** One `INSERT ... SELECT FROM unnest(...) ON CONFLICT DO UPDATE ... RETURNING (xmax = 0)` per batch of `UpsertBatchSize`; the flag tells new rows from refreshed ones. `first_seen_at` and `posted_at` are kept on update. The statement returns the ids of the rows it inserted, and those ids feed step 7.
- **Old jobs are not "new".** `first_seen_at` is `now()` for a job posted within `FirstFetchHours` (or with a future date), and the job's own `posted_at` when it is older. W2 and the "new since last email" logic read `first_seen_at`, so a company's back catalogue, whether it arrives on the first fetch or the second, is stored but never emailed. A job with no posted date is skipped on a company's first fetch (its age is unknown) and stored as new on later ones. A failed first fetch leaves `last_fetched_at` empty.
- **Greenhouse.** `GET {BaseUrl}/{slug}/jobs?content=true`, one call per company (a big board is several MB). `posted_at` is `first_published`, else `updated_at`. The description is decoded and stripped to plain text, cut to `DescriptionMaxChars`. `work_mode` is guessed from the location and title (hybrid, remote, onsite, or unknown with no location). Jobs without an id, title or http(s) link are skipped. 429, 5xx, timeouts and connection errors are retried `Retries` times with backoff (and `Retry-After`); 404 and other 4xx are not. NUL characters (which Postgres cannot store) are removed from text fields, and the HTML-to-text regexes have a 1 s timeout so odd markup cannot hang a run.
- **Admin alert.** There is no alert channel yet. At `FailureFlagThreshold` failures in a row a warning is logged, and an all-failed run logs an error; the admin screens read `consecutive_failures` and the failed run.
- **Configuration binding.** `FetchOptions.SlotTimes` has no default items on purpose, because .NET configuration binding adds config items to an existing array and would double the list.
- **Not covered.** Rebuilding `job_roles` after an admin edits role keywords is not built; only jobs new in a run are matched.

### How W1 runs, in short

1. **Start.** With `Workers:Enabled=true` the app starts W0 (migrations, repairs; it also fails `fetch_runs` stuck in `running`), then W1.
2. **Trigger.** W1 wakes at startup and then every `Fetch:CheckIntervalSec` (60 s). Each wake-up only asks `SlotScheduler` "is a slot due?". There is no separate slot worker: the timer, the due check and the run all belong to W1. Most wake-ups find nothing due and do nothing.
3. **Due.** A slot (morning 06:00, afternoon 12:00, evening 17:00 in `Fetch:TimeZone`) is due from its time until `MaxLatenessHours` later, unless it already succeeded today, is running, or has failed `MaxRunsPerSlot` times.
4. **Run.** Take the advisory lock, then: create the `fetch_runs` row, load active companies, fetch each from Greenhouse (5 at a time), upsert jobs, deactivate vanished jobs, update each company, store `job_roles` for new jobs, close the run (`success`, `partial` or `failed`), and plan the slot (`notification_schedule` to `pending`). Release the lock.
5. **Hand-off.** W1 only writes tables. W2 (not built yet) reads the `pending` rows; W3 sends what W2 prepares.

### Changing, adding and testing slots

- **Change the times.** Edit `Fetch:SlotTimes` (`HH:mm`, exactly 3 values: morning, afternoon, evening) in `appsettings.json` or with `Fetch__SlotTimes__0` to `__2`. No code change.
- **Add a fourth slot.** Not just config. Add the name to `SlotScheduler.SlotTypes`, and write a migration, because the CHECK constraints on `fetch_runs`, `notification_schedule` and `email_deliveries` only allow morning, afternoon and evening. Also review `plans.max_slots_per_day` (1 to 3) and the email templates.
- **Run now.** There is no admin endpoint yet. For a local test set all three times to `00:00` and `Fetch__MaxLatenessHours=24`, so every slot is due at once. In code or tests call `FetchProcessor.RunSlotAsync(slot, ct)`, which skips the due check. A run-now admin endpoint is not built.
- **Run it locally without Docker (Podman).** Testcontainers cannot reach Podman on Windows here, so start Postgres yourself, for example `podman run -d --name fletchwise-pg -e POSTGRES_USER=app -e POSTGRES_PASSWORD=change-me -e POSTGRES_DB=jobalert -p 55432:5432 postgres:16`. If `localhost` does not reach the container, use the Podman VM's address (`wsl -d podman-machine-default -- ip -4 -o addr show eth0`). Start the API with `Workers__Enabled=true` and `ConnectionStrings__Default` set; migrations run at startup. Insert a company (`INSERT INTO companies (name, ats_slug, company_type_id) VALUES ('Stripe','stripe',2)`) and watch `fetch_runs`, `jobs` and `job_roles`. For the tests set `TEST_POSTGRES_CONNECTION` (see [CLAUDE.md](../.claude/CLAUDE.md)).
- **What a first run looks like.** Stripe's first fetch stores all 728 jobs, but only the 7 posted in the last 24 hours count as new (`jobs_new` 7; the other 721 are back-dated). The next run stores nothing new, and later runs add only jobs that appeared since.

**First fetch for a new company:** store everything, but back-date `first_seen_at` to `posted_at` for jobs older than `FirstFetchHours`, so onboarding a company never floods users. (Earlier the first fetch kept only the last 24 hours and the second inserted the rest as new, which would have emailed the whole board one slot later.) Caveat: a job posted 24 to 48 hours ago is stored as already old but can still fall inside W2's 48-hour window.

| Failure | Handling |
|---------|----------|
| One company fails | Record it and continue. Never stops the run |
| All companies fail | Run `failed`, slot is not planned, admin alerted |
| Crash mid-run | W0 statement F marks the run failed, and the next minute's check retries the slot |

## W2: Prepare worker

**Trigger.** Every 1 minute. If a claimed batch was full (50), it loops again immediately.

Claim (Queue 1), raw SQL via `Database.SqlQueryRaw<ClaimedRow>`:

```sql
UPDATE notification_schedule SET status='processing', locked_at=now(), attempts=attempts+1
WHERE id IN (SELECT id FROM notification_schedule
             WHERE status='pending' AND next_run_at <= now()
             ORDER BY next_run_at LIMIT 50 FOR UPDATE SKIP LOCKED)
RETURNING id, user_id, slot_type;
```

| Step | Action |
|------|--------|
| 1 | Load user, plan and preferences. If inactive, unsubscribed or alerts off: schedule `idle`, stop |
| 2 | `@cutoff = GREATEST(last delivered job's first_seen_at, now() - 48h)`. A first-time user gets only the last 24 to 48 h |
| 3 | Run the match query below (`AsNoTracking`) |
| 4 | No jobs: schedule `idle`, no email, log "skipped: no jobs" |
| 5 | Plan limit: free keeps the first 4 (newest first), others keep all. Save `total_matches` |
| 6 | One explicit transaction: insert `email_deliveries` (`ready`, `next_attempt_at = now()`, `plan_code`, `job_count`, `total_matches`); insert `user_job_deliveries` with `position`; set the schedule row `idle` |
| 7 | Unique key `(user_id, slot_type, local_date)` hit: the email was already prepared, so set the schedule row `idle` |

Match query (LINQ over `UserRoles`, `JobRoleMatches`, `Jobs`, `Companies`; raw SQL if a filter does not translate):

```sql
SELECT DISTINCT j.*
FROM user_roles ur
JOIN job_roles jr ON jr.role_id = ur.role_id
JOIN jobs j       ON j.id = jr.job_id
JOIN companies c  ON c.id = j.company_id
WHERE ur.user_id = @uid
  AND j.is_active AND j.first_seen_at > @cutoff
  AND c.company_type_id IN (SELECT company_type_id FROM user_company_types WHERE user_id = @uid)
  AND NOT EXISTS (SELECT 1 FROM user_job_deliveries d WHERE d.user_id = @uid AND d.job_id = j.id)
  -- optional filters, added only when the user set them:
  AND (@modes IS NULL OR j.work_mode = ANY(@modes))
  AND (@locs  IS NULL OR j.location ILIKE ANY(@locPatterns))
  AND NOT (j.title ILIKE ANY(@excludedPatterns))
ORDER BY j.first_seen_at DESC;
```

| Failure | Handling |
|---------|----------|
| Exception during matching or insert | The transaction rolls back. Set the row back to `pending` with `next_run_at = now() + backoff` (1, 5, 15 min). After 3 attempts: `failed` |
| Crash mid-claim | W0 statements A and B |

## W3: Send worker

**Trigger.** Once at startup, then every `Send:IntervalSec` (150 s). One batch per run, no immediate re-loop, so the database and the SMTP relay rest between runs. Batch of `BatchSize`, throttled to `RatePerSec`.

**Daily cap.** Brevo's free plan allows 300 emails a day. Before each run the worker counts rows with `sent_at` in the last 24 hours (rolling, because the provider's reset time is not confirmed) and claims at most `DailyLimit - sent`. Rows over the cap stay `ready` and use no attempt. If `Email:FromAddress` or `Email:MessageIdDomain` is empty the worker logs a warning and claims nothing.

Claim (Queue 2), `LIMIT` is `min(BatchSize, remaining quota)`:

```sql
UPDATE email_deliveries SET status='sending', locked_at=now(), attempts=attempts+1
WHERE id IN (SELECT id FROM email_deliveries
             WHERE status='ready' AND next_attempt_at <= now()
             ORDER BY next_attempt_at LIMIT 20 FOR UPDATE SKIP LOCKED)
RETURNING id;
```

| Step | Action |
|------|--------|
| 1 | Load the delivery, its jobs (`user_job_deliveries` joined to `jobs`, ordered by `position`) and the user |
| 2 | Pre-send checks: if the user is missing, deactivated or unsubscribed, or the email was queued more than `MaxAgeHours` (3) ago, or it has no jobs: mark `failed` with the reason and release the jobs |
| 3 | Render the template by `plan_code` (free: 4 jobs plus "total_matches - job_count more, upgrade"; pro and premium: full list). The templates carry no unsubscribe, preferences, upgrade or on-demand links yet, and no `List-Unsubscribe` header is sent (to be added with the unsubscribe endpoint). An unknown `plan_code` is a permanent failure |
| 4 | Build the Message-ID, then send via `IEmailSender` (`SmtpEmailSender`, MailKit). Message-ID = `SHA-256("deliveryId\|userId\|slotType\|localDate")` in hex, as `<hash@Email:MessageIdDomain>` (`MessageIdFactory`). It is the same on every retry |
| 5a | Accepted: `sent`, `provider_message_id` (the Message-ID, without angle brackets), `sent_at` |
| 5b | Transient error (connection, timeout, login, 4xx, other 5xx) and attempts left: `ready`, `next_attempt_at = now() + BackoffMinutes[attempts - 1]`, error saved. A retry can never run before the next 150 s run |
| 5c | Permanent error (recipient rejected with a 5xx) or `MaxAttempts` (5) used: `failed`, delete this delivery's `user_job_deliveries` rows so the jobs go out at the next slot, alert the admin |

The bounce and complaint webhook is an API endpoint, not a worker. It sets `email_deliveries.status` to `bounced` or `complained` by `provider_message_id`, and sets `users.unsubscribed_at` on a complaint.

**Duplicate safety.** If the app crashes after the provider accepted the email but before step 5a, the retry could send twice. A duplicate is the lesser evil. The Message-ID is the same on the retry. Host shutdown mid-send puts the row back to `ready` and gives the attempt back.

**Brevo notes.** SMTP login is the account email or an `ID@smtp-brevo.com` address, never the relay host name. The sending domain must be authenticated (SPF, DKIM, DMARC). It is not confirmed that the relay keeps our Message-ID; check this before building the bounce webhook, which looks deliveries up by it.

**Code.** `Send/SendWorker` (timer only), `Send/SendProcessor` (one run, testable), `Send/MessageIdFactory`, `JobAlert.Infrastructure/Email/SmtpEmailSender` and `SmtpErrorMapper`, `JobAlert.Core/Email/IEmailSender`.

## Email templates (W3 step 3)

`IEmailTemplateRenderer` (Core) with `EmailTemplateRenderer` (Workers/Send) fills one of `free.html`, `pro.html`, `premium.html` (embedded resources in `Send/Templates/`). Each job is rendered with `job-row.html` and injected as `{{JobsHtml}}`. Plain `{{Token}}` replacement, single pass, all values HTML-encoded, only http(s) links kept. A plain-text body is produced too. An unknown `plan_code` throws `ArgumentException` (treat as a permanent failure). The free template hides the "+N more" block when `total_matches` equals the jobs shown. Colours: background gradient #1a0b24 to #24102e.

| Plan | Content |
|------|---------|
| free | Jobs shown (4) and a "+N more" box (no button yet) |
| pro | Full list |
| premium | Stats (jobs, companies) and the full list |

Every email ends with "This is an automated email from Fletchwise. Please do not reply to this message." Links to unsubscribe, preferences, upgrade and on-demand fetch were removed from the templates for now and will return with those features.

## Cross-cutting rules

| Topic | Decision |
|-------|----------|
| Data access | EF Core with Npgsql for all DB work. One `AppDbContext`, created per loop iteration from `IServiceScopeFactory`. Never hold one for the life of a worker |
| Multiple instances | W1 uses the advisory lock. W0, W2 and W3 are safe through idempotent SQL and `SKIP LOCKED` |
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
| Queue claim (`FOR UPDATE SKIP LOCKED ... RETURNING`) | `Database.SqlQueryRaw<ClaimedRow>(sql, params).ToListAsync()` |
| Role matching into `job_roles` (`unnest`, `phraseto_tsquery`) | Raw SQL through the DbContext |
| Per-user match query | LINQ with `AsNoTracking()`, raw SQL if a filter cannot be translated |
| Email record plus job links | One explicit transaction: `BeginTransactionAsync`, add entities, `SaveChangesAsync`, `CommitAsync` |

If `EnableRetryOnFailure()` is ever enabled, wrap manual transactions in `Database.CreateExecutionStrategy().ExecuteAsync(...)`.

## Test plan (xUnit + Testcontainers PostgreSQL)

Do not use the EF in-memory provider: it ignores `SKIP LOCKED`, partial indexes and PostgreSQL types.

| Worker | Key tests |
|--------|-----------|
| W0 | Stuck and stale scenarios for schedule rows, stuck and stale emails, orphan fetch run; idempotent when run twice; runs before the workers |
| W1 | Upsert does not duplicate; vanished jobs set inactive; one failing company does not stop the run; `job_roles` created; slot plan converts timezones; `GREATEST(now())` when late; inactive users not planned; catch-up after a restart; advisory lock blocks a second instance |
| W2 | Matching (role, company type, filters, excluded words); never repeats a job; free limit of 4 with correct `total_matches`; no jobs means no email; unique-key violation handled; rollback leaves no half-written rows; two workers never claim the same row |
| W3 | Free vs pro template; automated-mail line present; retry and backoff; 5th failure releases the jobs; permanent error fails at once; pre-send unsubscribe and inactive checks; stale email dropped; daily cap; two processors never claim the same row; provider faked via `IEmailSender` (`SendProcessorTests`, needs Docker) |
| End to end | Fake Greenhouse and fake email sender: fetch, prepare, send for 3 users, then assert the final table states |

## Build order

| Phase | Work | Output | Status |
|-------|------|--------|--------|
| 1 | Schema changes plus migrations (`email_deliveries` columns, `job_roles`) | DB ready | done |
| 2 | `IJobSource`, the Greenhouse client, W1 steps 1 to 8 | Jobs and `job_roles` populate | done |
| 3 | W1 step 9 plus the slot-time logic | Schedule rows go `pending` | done |
| 4 | W2 (match, limits, transaction) | `email_deliveries` created | todo |
| 5 | W3 with `IEmailSender`, `SmtpEmailSender` (Brevo) and `SendProcessor` | Emails sent | done in code; needs a real Brevo smoke test |
| 6 | W0 recovery D to F | Crash-safe | F done, D and E todo (A to C done) |
| 7 | Webhooks (bounce, unsubscribe), `/health`, an end-to-end test, a docker-compose run | v1 complete | todo |

## Main risks

| Risk | Mitigation |
|------|------------|
| Duplicate email after a crash between send and mark-sent | Provider idempotency key, the unique delivery key, and accepting a rare duplicate over a lost email |
| Jobs marked delivered but never sent | Release `user_job_deliveries` rows when an email fails or is dropped |
| Role keyword edits leave `job_roles` stale | Backfill matches for jobs from the last 48 h when an admin saves a role |
| Email deliverability (spam folder) | SPF, DKIM, DMARC, leave the SES sandbox, and test early |
| Slow startup because of migrations | Fine for v1. Later, run migrations as a separate deploy step |
