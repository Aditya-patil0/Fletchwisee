# Workers

ASP.NET Core (.NET 8) `BackgroundService`s in `backend/src/JobAlert.Workers/`, using EF Core with Npgsql for all database work. They are registered only when `Workers:Enabled` is true.

**Implementation status:** W0 has migrations and statements A to C. D to F are planned. W1, W2 and W3 are documented stubs; the full behaviour is also written as XML comments on each class.

## Architecture

```
Greenhouse --> [W1 FETCH] --> jobs, job_roles, fetch_runs, companies
                  |
                  +--> notification_schedule (pending + user's time)        QUEUE 1
                            | claim (SKIP LOCKED, every 1 min)
                       [W2 PREPARE] --> email_deliveries (ready) + user_job_deliveries   QUEUE 2
                                          | claim (SKIP LOCKED, every 15-30 s)
                                     [W3 SEND] --> email provider --> sent / retry / failed

[W0 STARTUP RECOVERY] runs once, first: migrations + repairs stuck rows in both queues
```

| # | Worker | Class | Type | Runs | Job |
|---|--------|-------|------|------|-----|
| W0 | Startup recovery | `Recovery/StartupRecoveryService` | `IHostedService` one-shot | Once at start, before the others | Migrate and repair stuck rows |
| W1 | Fetch | `Fetch/FetchWorker` | `BackgroundService` | Checks every minute, fetches at 3 slot times | Jobs in, role matches stored, slots planned |
| W2 | Prepare | `Prepare/PrepareWorker` | `BackgroundService` | Every 1 minute | Match jobs to each due user, create the email record |
| W3 | Send | `Send/SendWorker` | `BackgroundService` | Every 15 to 30 seconds | Send via the provider, retry, record the result |
| W4 | Housekeeping | not created | `BackgroundService` | Daily, later, not v1 | Expire subscriptions, trim logs |

Workers never call each other. They only read and write tables.

Registration order (in `ServiceCollectionExtensions.AddJobAlertWorkers`): recovery, then W1, W2, W3. Hosted services start in registration order and recovery is awaited first. If recovery throws, the app fails to start.

## Configuration

| Section | Keys |
|---------|------|
| `Workers` | `Enabled` |
| `Fetch` | `SlotTimes` (06:00, 12:00, 17:00 IST), `Concurrency` 5, `DelayMs` 150, `TimeoutSec` 20, `Retries` 3, `MaxLatenessHours` 2 |
| `Prepare` | `IntervalSec` 60, `BatchSize` 50, `CutoffHours` 48, `MaxAttempts` 3, `BackoffMinutes` [1, 5, 15] |
| `Send` | `IntervalSec` 20, `BatchSize` 20, `RatePerSec` 10, `MaxAttempts` 3, `BackoffMinutes` [1, 5, 15] |
| `Recovery` | `StuckAfterMinutes` 15, `StaleAfterHours` 3, `OrphanRunAfterHours` 1, `MaxAttempts` 3 |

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

**Trigger.** Every 15 to 30 s. Batch of 20, throttled to the provider's rate limit.

Claim (Queue 2):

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
| 2 | Pre-send checks: if the user unsubscribed or deactivated, or the email is older than 3 h: mark `failed` with the reason and release the jobs |
| 3 | Render the template by `plan_code` (free: 4 jobs plus "total_matches - job_count more, upgrade"; pro and premium: full list). Add the signed unsubscribe link and the `List-Unsubscribe` header |
| 4 | Call the provider via `IEmailSender`, passing the delivery id as an idempotency key if supported |
| 5a | Accepted: `sent`, `provider_message_id`, `sent_at` |
| 5b | Transient error (timeout, 429, 5xx): `ready`, `next_attempt_at = now() + backoff` (1, 5, 15 min), error saved |
| 5c | Permanent error (invalid address) or 3 attempts used: `failed`, delete this delivery's `user_job_deliveries` rows so the jobs go out at the next slot, alert the admin |

The bounce and complaint webhook is an API endpoint, not a worker. It sets `email_deliveries.status` to `bounced` or `complained` by `provider_message_id`, and sets `users.unsubscribed_at` on a complaint.

**Duplicate safety.** If the app crashes after the provider accepted the email but before step 5a, the retry could send twice. A duplicate is the lesser evil, and the provider idempotency key reduces it further.

## Email templates (W3 step 3)

`IEmailTemplateRenderer` (Core) with `EmailTemplateRenderer` (Workers/Send) fills one of `free.html`, `pro.html`, `premium.html` (embedded resources in `Send/Templates/`). Each job is rendered with `job-row.html` and injected as `{{JobsHtml}}`. Plain `{{Token}}` replacement, single pass, all values HTML-encoded, only http(s) links kept. A plain-text body is produced too. An unknown `plan_code` throws `ArgumentException` (treat as a permanent failure). The free template hides the "+N more" block when `total_matches` equals the jobs shown. Colours: background gradient #1a0b24 to #24102e.

| Plan | Content |
|------|---------|
| free | Jobs shown (4), "+N more" and upgrade button |
| pro | Full list, preferences note |
| premium | Stats (jobs, companies), full list, on-demand button |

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
| W3 | Free vs pro template; unsubscribe link present; retry and backoff; 3 failures release the jobs; pre-send unsubscribe check; stale email dropped; provider faked via `IEmailSender` |
| End to end | Fake Greenhouse and fake email sender: fetch, prepare, send for 3 users, then assert the final table states |

## Build order

| Phase | Work | Output | Status |
|-------|------|--------|--------|
| 1 | Schema changes plus migrations (`email_deliveries` columns, `job_roles`) | DB ready | done |
| 2 | `IJobSource`, the Greenhouse client, W1 steps 1 to 8 | Jobs and `job_roles` populate | todo |
| 3 | W1 step 9 plus the slot-time logic | Schedule rows go `pending` | todo |
| 4 | W2 (match, limits, transaction) | `email_deliveries` created | todo |
| 5 | W3 with a fake `IEmailSender`, then the real SES or Resend sender | Emails sent | todo |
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
