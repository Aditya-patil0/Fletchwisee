# Workers

ASP.NET Core (.NET 8) `BackgroundService`s in `backend/src/JobAlert.Workers/`, using EF Core with Npgsql for all database work. They are registered only when `Workers:Enabled` is true.

**Implementation status:** W0 has migrations and statements A to C. D to F are planned. W2 and W3 are done. W1 is a documented stub; its full behaviour is also written as XML comments on the class. Until W1 exists, nothing fills Queue 1, so W2 finds no work.

## Architecture

```
Greenhouse --> [W1 FETCH] --> jobs, job_roles, fetch_runs, companies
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
| W3 | Send | `Send/SendWorker` | `BackgroundService` | Every 150 seconds (2.5 min), one batch per run | Send via Brevo SMTP, retry, record the result |
| W4 | Housekeeping | not created | `BackgroundService` | Daily, later, not v1 | Expire subscriptions, trim logs |

Workers never call each other. They only read and write tables.

Registration order (in `ServiceCollectionExtensions.AddJobAlertWorkers`): recovery, then W1, W2, W3. Hosted services start in registration order and recovery is awaited first. If recovery throws, the app fails to start.

## Configuration

| Section | Keys |
|---------|------|
| `Workers` | `Enabled` |
| `Fetch` | `SlotTimes` (06:00, 12:00, 17:00 IST), `Concurrency` 5, `DelayMs` 150, `TimeoutSec` 20, `Retries` 3, `MaxLatenessHours` 2 |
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
| F | Orphan fetch runs | `fetch_runs` `running` older than 1 h goes to `failed`, so W1 can retry that slot | planned |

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
| 7 | After all companies: insert `job_roles` for new jobs (`first_seen_at >= runStartedAt`) with the keyword match below |
| 8 | Close the run: `finished_at`, status `success`, `partial` (some companies failed) or `failed` (all failed), plus totals |
| 9 | Plan the slot (only if the run is `success` or `partial`) |

Step 7, store role matches once per job:

```sql
INSERT INTO job_roles (job_id, role_id)
SELECT j.id, r.id
FROM jobs j
CROSS JOIN roles r
CROSS JOIN LATERAL unnest(r.title_keywords) kw
WHERE j.first_seen_at >= @runStartedAt
  AND r.is_active
  AND j.title_tsv @@ phraseto_tsquery('english', kw)
ON CONFLICT DO NOTHING;
```

Step 9, plan the slot:

```sql
UPDATE notification_schedule ns
SET status='pending',
    next_run_at = GREATEST(now(), (@today + ns.local_time) AT TIME ZONE u.timezone),
    attempts = 0, locked_at = NULL, updated_at = now()
FROM users u
WHERE u.id = ns.user_id
  AND ns.slot_type = @slot AND ns.is_enabled
  AND ns.status IN ('idle','failed')
  AND u.is_active AND u.alerts_enabled AND u.onboarding_completed AND u.unsubscribed_at IS NULL;
```

`GREATEST(now(), ...)` means that if the fetch finishes after a user's chosen time, they get the email straight away rather than a skipped slot.

**First fetch for a new company:** keep only jobs published in the last 24 hours, so the first run does not create a flood. Later runs insert everything not already stored.

| Failure | Handling |
|---------|----------|
| One company fails | Record it and continue. Never stops the run |
| All companies fail | Run `failed`, slot is not planned, admin alerted |
| Crash mid-run | W0 statement F marks the run failed, and the next minute's check retries the slot |

## W2: Prepare worker

**Trigger.** Once at startup, then every `Prepare:IntervalSec` (60 s). It then runs batch after batch until no row is due.

**Data access.** EF Core LINQ only, no raw SQL. Each query loads what the whole batch needs, so the number of queries does not grow with the number of users.

**Claim (Queue 1).** In one transaction:

1. Read the ids of up to `BatchSize` (50) rows that are `pending` and due, oldest first.
2. `ExecuteUpdateAsync` sets those that are still `pending` to `processing`, with `locked_at = now()` and `attempts + 1`. PostgreSQL locks each row and checks the status again, so with several workers each row goes to only one of them. If another worker took them all, start again at 1.
3. Read back the rows with `locked_at = now()`. In PostgreSQL `now()` is the start of the transaction, so these are exactly the rows this transaction updated.

This replaces `FOR UPDATE SKIP LOCKED`, which EF Core cannot express. The difference: a second worker waits a moment for the first one's claim instead of skipping its rows.

**Prepare the batch** (`PrepareProcessor`):

| Step | Action |
|------|--------|
| 1 | Load the active jobs of the last `CutoffHours` (48) with their roles, once per batch and without the description |
| 2 | Load each row's user, plan and filters, then the roles and company types. Users who are inactive, unsubscribed or have paused alerts are left out |
| 3 | Load when each user's newest delivered job was first seen |
| 4 | Match each user with the recent jobs in memory, newest first. Count all matches, then apply the plan limit (free keeps 4) |
| 5 | Leave out emails that already exist for the same user, slot and day |
| 6 | One transaction: insert `email_deliveries` (`ready`, due at once, `plan_code`, `job_count`, `total_matches`), insert `user_job_deliveries` with `position`, set all the schedule rows to `idle` |

**Which jobs match.** All of these must hold:

- The job has one of the user's roles (`job_roles`), and its company one of the user's company types.
- It is active, and newer than the cutoff: the newest job already delivered to this user, but never more than 48 hours back. This is also why no job is sent twice; the primary key of `user_job_deliveries` guarantees it.
- Work mode: one the user chose, if they chose any.
- Location: contains one of the user's cities, if they chose any. Only the part before the comma counts, because the user's "Pune, Maharashtra" is "Pune, India" on a job board. Remote jobs match every location.
- The title contains none of the excluded words.

The salary filter is not applied, because `jobs` has no salary. `experience_years` and `skills` are not used either.

**Other rules**

- **No jobs:** no email; the row goes to `idle`.
- **Already prepared:** the unique key `(user_id, slot_type, local_date)` keeps the first email, and the row goes to `idle`. If another worker adds the email between steps 5 and 6, the insert fails and the retry finds it.
- **`local_date`** is the day the slot was planned for, in the user's timezone, even if the worker runs after midnight.
- **Two due slots of one user** are prepared one after the other, so the second does not repeat the jobs of the first.

| Failure | Handling |
|---------|----------|
| Preparing a batch fails | Nothing is saved. The rows are tried again one by one, so one bad row does not hold up the others |
| One row fails | Back to `pending` with `next_run_at = now() + BackoffMinutes[attempts - 1]` (1, 5, 15 min) and `last_error`. After `MaxAttempts` (3): `failed`, until W1 plans it again |
| Host shutdown, or the recent jobs cannot be loaded | Unfinished rows go back to `pending` and get their attempt back |
| Crash mid-claim | W0 statements A and B |

**Speed.** A batch of 50 users takes about 0.3 s with 4 jobs per email, so about 1 minute for 10,000 users due at the same time. Most of the time goes into saving the job links, so it grows with the number of jobs: about 1.8 s when most users get around 370 jobs each. Measured on a laptop with 60,000 jobs (2,900 of them recent) and 1.2 million past deliveries.

Do not match users against `jobs` in the database, one user at a time. PostgreSQL then reads every job ever stored for the user's roles, which took about 15 s per batch.

**Code.** `Prepare/PrepareWorker` (timer only), `Prepare/PrepareProcessor` (one batch, testable), `Backoff` (retry delays, shared with W3).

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
| W2 | Matching (role, company type, filters, excluded words); never repeats a job; free limit of 4 with correct `total_matches`; no jobs means no email; unique-key violation handled; a bad row does not stop the others; retry and giving up; two slots of one user; timezones; shutdown gives rows back; two workers never claim the same row (`PrepareProcessorTests`, needs Docker) |
| W3 | Free vs pro template; automated-mail line present; retry and backoff; 5th failure releases the jobs; permanent error fails at once; pre-send unsubscribe and inactive checks; stale email dropped; daily cap; two processors never claim the same row; provider faked via `IEmailSender` (`SendProcessorTests`, needs Docker) |
| End to end | Fake Greenhouse and fake email sender: fetch, prepare, send for 3 users, then assert the final table states |

## Build order

| Phase | Work | Output | Status |
|-------|------|--------|--------|
| 1 | Schema changes plus migrations (`email_deliveries` columns, `job_roles`) | DB ready | done |
| 2 | `IJobSource`, the Greenhouse client, W1 steps 1 to 8 | Jobs and `job_roles` populate | todo |
| 3 | W1 step 9 plus the slot-time logic | Schedule rows go `pending` | todo |
| 4 | W2 (match, limits, transaction) | `email_deliveries` created | done |
| 5 | W3 with `IEmailSender`, `SmtpEmailSender` (Brevo) and `SendProcessor` | Emails sent | done in code; needs a real Brevo smoke test |
| 6 | W0 recovery D to F | Crash-safe | todo (A to C done) |
| 7 | Webhooks (bounce, unsubscribe), `/health`, an end-to-end test, a docker-compose run | v1 complete | todo |

## Main risks

| Risk | Mitigation |
|------|------------|
| Duplicate email after a crash between send and mark-sent | Provider idempotency key, the unique delivery key, and accepting a rare duplicate over a lost email |
| Jobs marked delivered but never sent | Release `user_job_deliveries` rows when an email fails or is dropped |
| Role keyword edits leave `job_roles` stale | Backfill matches for jobs from the last 48 h when an admin saves a role |
| Email deliverability (spam folder) | SPF, DKIM, DMARC, leave the SES sandbox, and test early |
| Slow startup because of migrations | Fine for v1. Later, run migrations as a separate deploy step |
