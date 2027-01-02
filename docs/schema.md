# Database schema

PostgreSQL 16, accessed only through EF Core (Npgsql). 26 tables, created by 26 migrations. This is the v2 schema for the 3-worker flow.

Flow diagrams are in [flows.md](flows.md).

Source of truth in code: entities in `backend/src/JobAlert.Core/Entities/`, mapping in `backend/src/JobAlert.Infrastructure/Persistence/Configurations/`.

## Conventions

- Table and column names are `snake_case`, produced by `UseSnakeCaseNamingConvention()` (EFCore.NamingConventions). C# properties stay PascalCase.
- All timestamps are `timestamptz` (UTC), mapped to `DateTimeOffset`. Defaults use the database's `now()`.
- Enum-like values are `varchar` with a CHECK constraint, not Postgres enums, so changing them is a normal migration.
- `gen_random_uuid()` is built into PostgreSQL 13+, so no extension is needed.
- `users.phone_encrypted` and `users.date_of_birth_encrypted` hold ciphertext as `text`. They are not `varchar(20)` or `date` as in the HLD.
- Array columns (`text[]`) map to `string[]`. `time` maps to `TimeOnly`, `date` to `DateOnly`.
- Entity classes are mapped in `IEntityTypeConfiguration<T>` classes, never with data annotations.
- Naming trap: the entity `JobRole` is the `roles` table. The `job_roles` table is the entity `JobRoleMatch`.

## Tables and creation order

| # | Table | Migration | Group | Purpose |
|---|-------|-----------|-------|---------|
| 1 | plans | InitCore | Lookup (seed) | Plan limits: slots per day, jobs per email |
| 2 | company_types | InitCore, ProfileAndDashboard, JobSearchApis | Lookup (seed) | service, product, startup, gcc, other |
| 3 | roles | InitCore | Lookup (admin) | Job roles with title keywords for matching |
| 4 | users | InitCore, PasswordSignIn, ProfileAndDashboard, RemovePasswordSignIn, ClearGoogleIdPlaceholders | Identity | One row per user, who signs in with Google |
| 5 | user_preferences | InitCore, ProfileAndDashboard | Preferences | Filters, skills and experience, 1:1 with users |
| 6 | user_roles | InitCore, ProfileAndDashboard | Preferences (join) | Roles each user follows |
| 7 | user_company_types | InitCore | Preferences (join) | Company types each user follows |
| 8 | companies | JobsAndCompanies, JobSources2 | Jobs | Companies the fetch worker pulls from |
| 9 | jobs | JobsAndCompanies, JobSearchApis | Jobs | Jobs fetched from the job boards and the job search APIs |
| 10 | job_roles | WorkerOutbox | Jobs | Which roles each job matches (computed once at fetch time) |
| 11 | fetch_runs | JobsAndCompanies | Jobs (log) | One row per fetch run |
| 12 | notification_schedule | Notifications | Notifications | Per-user slots. **Queue 1**, the work queue |
| 13 | email_deliveries | Notifications, WorkerOutbox | Notifications | **Queue 2**, the send outbox |
| 14 | user_job_deliveries | Notifications | Notifications | Which job went to which user |
| 15 | subscriptions | BillingAndAudit | Billing (later) | Paid plan periods |
| 16 | payments | BillingAndAudit, BillingWebhook | Billing | Payment records, one per Razorpay payment |
| 17 | audit_log | BillingAndAudit | Audit | Admin changes with before and after |
| 18 | user_jobs | ProfileAndDashboard | Jobs | Jobs a user saved or marked as applied |
| 19 | webhook_events | BillingWebhook | Billing | Every Razorpay webhook event: id, type, time, payment, status, attempts, note |
| 20 | admin_alerts | AdminAlerts | Audit | Alerts already emailed to the admins, one per key |
| 21 | app_limits | AppLimits | Settings | Admin-set limits on what a user may enter in the profile |
| 22 | payment_refunds | PaymentEventsFailuresRefunds | Billing | Refunds Razorpay reported, one per refund id |
| 23 | job_apis | JobSearchApis, JobSources2 | Settings (seed) | The job sources: switch, encrypted keys, searches per run, monthly limit, last run |
| 24 | job_search_settings | JobSearchApis | Settings (seed) | What the job search APIs are asked for. One row |
| 25 | job_api_calls | JobSources2 | Settings (log) | How many calls each job search API got in each month |
| 26 | otp_challenges | OtpChallenges | Security | Emailed confirmation codes (hashed) and, through `verified_at`, the flag that a purpose is unlocked |

## Migrations

| Migration | Contents |
|-----------|----------|
| `InitCore` | Tables 1 to 7 plus seed data (plans, company types, roles with keywords) |
| `JobsAndCompanies` | companies, jobs (with `title_tsv` and GIN index), fetch_runs |
| `Notifications` | notification_schedule (partial indexes), email_deliveries (v1 shape), user_job_deliveries |
| `BillingAndAudit` | subscriptions, payments, audit_log |
| `WorkerOutbox` | **v2.** Creates `job_roles`. Adds `total_matches`, `attempts`, `next_attempt_at`, `locked_at`, the `ready`/`sending` statuses and two partial indexes to `email_deliveries`. Converts v1 `queued` rows to `ready` (claimable now). `Down` maps `ready`/`sending` back to `queued` |
| `PasswordSignIn` | `users`: adds `username`, `password_hash` and `password_changed_at`, and makes `google_sub` nullable. `Down` gives password-only users a placeholder `google_sub` |
| `ProfileAndDashboard` | Creates `user_jobs` and adds the company type `gcc`. Adds the profile columns to `users`, `is_primary` to `user_roles`, and `experience`, `dream_companies` and `qualification` to `user_preferences`. `Down` turns GCC companies into product companies and removes GCC from the users' choices |
| `RemovePasswordSignIn` | `users`: drops `username`, `password_hash` and `password_changed_at` with their index and checks. `google_sub` stays nullable for accounts made with a password, which get their Google id at the next Google sign-in. `Down` adds the columns back empty and gives accounts without a Google id a placeholder, so they cannot sign in |
| `UpdatePlanPrices` | `plans`: Pro from 200 to 399 and Premium from 1000 to 799 (data only, no schema change). `Down` puts the old prices back |
| `UpdateFreeJobsPerEmail` | `plans`: Free from 4 to 3 jobs per email (data only, no schema change). `Down` puts 4 back |
| `ClearGoogleIdPlaceholders` | `users`: sets `google_sub` back to NULL where an undo of `RemovePasswordSignIn` left the placeholder `none-<id>`, so the owner is linked to Google by email at the next sign-in (data only). `Down` does nothing |
| `PaymentReceiptSentAt` | `payments.receipt_sent_at` (nullable). Payments already stored are set to their `created_at`, so nobody gets a late receipt. `Down` drops the column |
| `AdminAlerts` | Creates `admin_alerts` with a unique index on `key` and an index on `sent_at`. `Down` drops it |
| `SeedCompanies` | Data only. Inserts 48 companies with a Greenhouse board (34 product-based, 14 startups; none Service-based or GCC) with `ON CONFLICT DO NOTHING`, so a company with the same name or slug is left as it is. `Down` deletes only those slugs that were never fetched (`last_fetched_at` is null) and have no `created_by`, so a company with jobs stays |
| `AppLimits` | Creates `app_limits` (key, value, updated_at) with a CHECK that the value is not negative. No rows are inserted: the defaults live in the API. `Down` drops the table |
| `BillingCheckouts` | Created `billing_checkouts` (dropped again by `PaymentEventsFailuresRefunds`) |
| `SeedIndiaHiringCompanies` | Data only. Inserts 10 more companies with a Greenhouse board and open jobs in India (Pure Storage, Rubrik, Netskope, Druva, 6sense, Tide, Sumo Logic, New Relic, JFrog, ZoomInfo; 9 product-based, 1 startup), because most of the `SeedCompanies` list hires in the US and Europe. Same rules as `SeedCompanies`: `ON CONFLICT DO NOTHING`, and `Down` deletes only never-fetched rows without a `created_by` |
| `JobSearchApis` | Creates `job_apis` and `job_search_settings` with their first values. Adds `jobs.source` (existing jobs: `greenhouse`), the company type `other`, and `api` to the values of `companies.ats_type`. Adds the roles Data / Business Analyst and AI Engineer (`ON CONFLICT DO NOTHING`, so a role an admin already made stays as it is) and matches the jobs of the last 30 days with them. `Down` deletes the jobs and companies the APIs brought and the two tables, saved keys included; the two roles stay, because users may follow them |
| `JobSources2` | `companies`: adds `ats_host` and `ats_site` (Workday), allows the board types `lever`, `ashby`, `smartrecruiters` and `workday`, and makes `(ats_type, ats_slug, ats_site)` unique instead of `(ats_type, ats_slug)`. `job_apis`: adds `monthly_limit`, the status `limit`, and rows for the four boards and `bright_data` (55 searches per run); sets the monthly limits; Adzuna goes from 40 to 25 searches per run where it was still 40. Creates `job_api_calls`. `Down` keeps the companies of the new boards as `api` companies with their jobs, deletes the five rows (with the Bright Data key) and the counts, and puts Adzuna's 25 back to 40 |
| `AllowAdminGrantOtp` | `otp_challenges`: `ck_otp_challenges_purpose` also allows `admin_grant`. `Down` deletes the `admin_grant` rows (only codes), then puts the old rule back |
| `OtpChallenges` | Creates `otp_challenges` with CHECKs on `purpose` and `attempts_left`, an index `(user_id, purpose, created_at DESC)` and one on `expires_at`. Nothing is seeded. To allow a new purpose later, add a migration that replaces `ck_otp_challenges_purpose`; see [Confirmation codes](backend-architecture.md#confirmation-codes-otp). `Down` drops the table |
| `UnsubscribeReasonsAndUsersExport` | `users`: adds `unsubscribe_reason` (with its CHECK) and `unsubscribe_note`. `otp_challenges`: the purpose CHECK also allows `users_export`. `Down` deletes the `users_export` codes first, then drops the columns and puts the old rule back |
| `AllowOnDemandSlot` | `notification_schedule.slot_type` also allows `on_demand`. `Down` deletes the on-demand rows first (their emails keep their slot type), then puts the old rule back |
| `WidenJobMatching` | Adds `jobs.remote_countries`. Adds the role Software Engineer and more title keywords for five others, without touching what an admin changed, and matches the jobs of the last 30 days again. `Down` drops the column only |
| `BillingWebhook` | `payments`: `user_id` becomes nullable (a payment nobody was matched to), adds `email` and `provider_subscription_id`. Creates `webhook_events`. `Down` deletes payments without a user |
| `PaymentEventsFailuresRefunds` | Payment links only. `payments`: adds `failure_code`, `failure_reason`, `failed_at`, `last_event_at`, `failure_notice_sent_at` and the CHECK `ck_payments_status` (failed, review, captured, partially_refunded, refunded). `webhook_events`: adds `event_type`, `event_created_at`, `payment_id`, `status` (CHECK; old rows become `processed`), `attempts`, `note`, `processed_at`. Creates `payment_refunds`; drops `billing_checkouts`. `Down` recreates `billing_checkouts` empty |
| `WidenPaymentStatus` | `payments.status` from 16 to 20 characters, because `partially_refunded` is 18. `Down` turns those rows back to `captured` first |

Rules: migrations are generated with `dotnet ef migrations add <Name> --project src/JobAlert.Infrastructure --startup-project src/JobAlert.Api` from `backend/`, committed, and applied by the startup recovery service (`Database.MigrateAsync()`). Never edit a migration that has already been committed; add a new one. No hand-run SQL against a shared database.

## 1. plans

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | smallint | N | none | PK, fixed ids 1, 2, 3 (not identity) |
| code | varchar(20) | N | none | UNIQUE: free, pro, premium |
| name | varchar(50) | N | none | Display name |
| price_inr | int | N | 0 | CHECK >= 0 |
| max_slots_per_day | smallint | N | 1 | CHECK between 1 and 3 |
| max_jobs_per_email | smallint | Y | none | NULL means all jobs, up to `Prepare:MaxJobsPerEmail` (40) in one email |
| allows_on_demand | boolean | N | false | |
| is_active | boolean | N | true | |

Seed: (1, free, Free, 0, 1, 3, false), (2, pro, Pro, 399, 3, NULL, false), (3, premium, Premium, 799, 3, NULL, true). Launch values were prices 200 and 1000 and 4 jobs per email for Free; `UpdatePlanPrices` and `UpdateFreeJobsPerEmail` changed them.

## 2. company_types

| Column | Type | Null | Notes |
|--------|------|------|-------|
| id | smallint | N | PK, fixed ids |
| code | varchar(20) | N | UNIQUE: service, product, startup, gcc, other |
| name | varchar(50) | N | |

Seed: (1, service, Service-based), (2, product, Product-based), (3, startup, Startup), (4, gcc, GCC), (5, other, Other).

**Other** is for a company nobody has given a type yet, which is how the job search APIs bring them. Its jobs go to every user, whatever types they chose. Users cannot choose it; admins can.

## 3. roles (entity `JobRole`)

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | int | N | identity | PK |
| name | varchar(100) | N | none | UNIQUE |
| slug | varchar(100) | N | none | UNIQUE |
| title_keywords | text[] | N | '{}' | Phrases matched against job titles |
| is_active | boolean | N | true | |
| sort_order | int | N | 0 | |
| created_at, updated_at | timestamptz | N | now() | |

## 4. users

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | uuid | N | gen_random_uuid() | PK |
| google_sub | varchar(64) | Y | none | UNIQUE, the login key. NULL only for an account made when password sign-up existed, until its owner signs in with Google |
| email | varchar(320) | N | none | UNIQUE, lower-case. CHECK `email = lower(email)` |
| full_name | varchar(200) | Y | none | |
| avatar_url | text | Y | none | |
| phone_encrypted | text | Y | none | E.164, encrypted with AES-256-GCM and `Encryption:Key`. NULL until onboarding |
| phone_country | varchar(2) | Y | none | Country of the number. Some countries share a dialling code |
| phone_on_whatsapp | boolean | N | false | |
| city | varchar(120) | Y | none | Where the user lives. NULL until onboarding step 1 is saved |
| linkedin_url | varchar(300) | Y | none | |
| photo | text | Y | none | A small picture as a data URL, at most 60,000 characters |
| date_of_birth_encrypted | text | Y | none | Not used: no screen asks for it |
| timezone | varchar(64) | N | 'Asia/Kolkata' | IANA name |
| role | varchar(16) | N | 'user' | CHECK in ('user','admin') |
| plan_id | smallint | N | 1 | FK plans(id) |
| onboarding_completed | boolean | N | false | |
| alerts_enabled | boolean | N | true | Global pause |
| unsubscribed_at | timestamptz | Y | none | |
| unsubscribe_reason | varchar(30) | Y | none | Why the user left, if they said on the unsubscribe page. CHECK `ck_users_unsubscribe_reason`: `found_job`, `too_many_emails`, `jobs_do_not_fit`, `other_site`, `other` (`LeaveReasons.All`). Cleared when alerts are turned back on from that page |
| unsubscribe_note | varchar(500) | Y | none | What else they wrote there. Shown to admins only in the users download |
| consent_terms_at | timestamptz | Y | none | |
| consent_analytics | boolean | N | false | |
| is_active | boolean | N | true | |
| last_login_at | timestamptz | Y | none | |
| created_at, updated_at | timestamptz | N | now() | |

Indexes: UNIQUE on `google_sub` and `email`; `(plan_id)`.

## 5. user_preferences

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| user_id | uuid | N | none | PK and FK users(id) ON DELETE CASCADE |
| experience | varchar(20) | Y | none | As the user chose it, for example `3–5 yrs`. NULL until onboarding step 3 is saved |
| experience_years | smallint | Y | none | The lower end of `experience` in whole years. CHECK between 0 and 60 |
| work_modes | text[] | N | '{}' | Subset of remote, hybrid, onsite. Empty means no filter |
| preferred_locations | text[] | N | '{}' | |
| salary_min_lpa, salary_max_lpa | numeric(6,2) | Y | none | CHECK min <= max when both set |
| skills | text[] | N | '{}' | |
| dream_companies | text[] | N | '{}' | Not used for matching |
| qualification | varchar(100) | Y | none | Not used for matching |
| excluded_keywords | text[] | N | '{}' | Whole words that a job title must not have. No screen sets it yet |
| created_at, updated_at | timestamptz | N | now() | |

## 6. user_roles

`user_id` uuid (FK users, CASCADE), `role_id` int (FK roles, **RESTRICT**), `is_primary` boolean default false. PK `(user_id, role_id)`, index `(role_id)`. The app allows a primary and an optional secondary role. Jobs are matched on both in the same way.

## 7. user_company_types

`user_id` uuid (FK users, CASCADE), `company_type_id` smallint (FK company_types). PK `(user_id, company_type_id)`. The app asks for at least 2.

## 8. companies

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | int | N | identity | PK |
| name | varchar(200) | N | none | UNIQUE |
| ats_type | varchar(20) | N | 'greenhouse' | CHECK in ('greenhouse','lever','ashby','smartrecruiters','workday','api'). `api`: added by a job search API, no board is known |
| ats_slug | varchar(100) | N | none | The board's name in its address, for example `stripe`; the tenant for Workday. Lever's are case-sensitive. For `api`: made from the name it was found with, so it is found again after an admin renames it |
| ats_host | varchar(100) | Y | none | Workday only, for example `acme.wd5.myworkdayjobs.com` |
| ats_site | varchar(100) | Y | none | Workday only, for example `Careers` |
| company_type_id | smallint | N | none | FK company_types(id) |
| website | text | Y | none | |
| is_active | boolean | N | true | Inactive companies are skipped by the fetch worker, and their jobs are not shown or emailed |
| last_fetched_at | timestamptz | Y | none | |
| last_fetch_status | varchar(10) | Y | none | CHECK in ('ok','failed') |
| last_error | text | Y | none | |
| consecutive_failures | smallint | N | 0 | At 5 or more, flagged for admin review |
| created_by | uuid | Y | none | FK users(id) ON DELETE SET NULL |
| created_at, updated_at | timestamptz | N | now() | |

Constraints and indexes: UNIQUE `(ats_type, ats_slug, ats_site)` where NULLs count as equal, because one Workday tenant can have several sites; CHECK `ck_companies_workday` (a Workday company has a host and a site); index `(is_active)`; index `(company_type_id)`.

## 9. jobs

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | bigint | N | identity | PK |
| company_id | int | N | none | FK companies(id) ON DELETE CASCADE |
| external_id | varchar(64) | N | none | The board's own job id (Workday: the requisition id at the end of the job's path). From a job search API: a hash of the title and city, so the same opening found by two APIs is one row |
| source | varchar(20) | N | 'greenhouse' | Where it was last found, a code from `job_apis` |
| title | varchar(500) | N | none | |
| location | varchar(300) | Y | none | |
| work_mode | varchar(10) | N | 'unknown' | CHECK in ('remote','hybrid','onsite','unknown') |
| remote_countries | text[] | N | '{}' | Countries a remote job can be done from, two capital letters. Empty: anywhere, or not remote. `ZZ`: a place we do not know. Filled by each fetch |
| department | varchar(200) | Y | none | |
| url | text | N | none | Application link |
| description_text | text | Y | none | Plain text, truncated to about 20 KB |
| posted_at | timestamptz | Y | none | first_published, else updated_at |
| first_seen_at | timestamptz | N | now() | Basis for "new since last email" |
| last_seen_at | timestamptz | N | now() | |
| is_active | boolean | N | true | False when the job vanishes from the feed |
| title_tsv | tsvector | N | generated | `GENERATED ALWAYS AS (to_tsvector('english', title)) STORED`. Shadow property, not on the entity |

Constraints and indexes: UNIQUE `(company_id, external_id)` is the dedup rule; index `(is_active, first_seen_at DESC)`; GIN index on `title_tsv`; index `(company_id)`.

## 10. job_roles (entity `JobRoleMatch`, new in v2)

Which roles each job matches, computed once by the fetch worker when a job is inserted. The prepare worker joins it instead of running text matching per user.

| Column | Type | Null | Notes |
|--------|------|------|-------|
| job_id | bigint | N | FK jobs(id) ON DELETE CASCADE |
| role_id | int | N | FK roles(id) ON DELETE CASCADE |

PK `(job_id, role_id)`; index `(role_id, job_id)`. When an admin changes a role's keywords, rebuild matches for jobs from the last 48 hours.

## 11. fetch_runs

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | bigint | N | identity | PK |
| slot_type | varchar(10) | N | none | CHECK in ('morning','afternoon','evening') |
| started_at | timestamptz | N | now() | |
| finished_at | timestamptz | Y | none | |
| status | varchar(10) | N | 'running' | CHECK in ('running','success','partial','failed') |
| companies_total, companies_failed | int | N | 0 | |
| jobs_seen, jobs_new | int | N | 0 | |
| error_summary | text | Y | none | |

Index `(slot_type, started_at DESC)`.

## 12. notification_schedule (Queue 1)

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | bigint | N | identity | PK |
| user_id | uuid | N | none | FK users(id) ON DELETE CASCADE |
| slot_type | varchar(10) | N | none | CHECK in ('morning','afternoon','evening','on_demand'). `on_demand` is the Premium request row: one per user, set to pending by `POST /api/me/alerts/now`, never planned by W1, and left out wherever the user's alert times are counted |
| local_time | time | N | none | The user's wanted time in their timezone |
| is_enabled | boolean | N | true | Enabled count capped by `plans.max_slots_per_day` |
| status | varchar(12) | N | 'idle' | CHECK in ('idle','pending','processing','sent','skipped','failed') |
| next_run_at | timestamptz | Y | none | UTC due time while pending |
| attempts | smallint | N | 0 | |
| locked_at | timestamptz | Y | none | Set when a worker claims the row |
| last_sent_at | timestamptz | Y | none | |
| last_error | text | Y | none | |
| created_at, updated_at | timestamptz | N | now() | |

Constraints and indexes: UNIQUE `(user_id, slot_type)`; partial index `(next_run_at) WHERE status = 'pending'` (claim query); partial index `(locked_at) WHERE status = 'processing'` (stuck-row recovery); CHECK `status <> 'pending' OR next_run_at IS NOT NULL`.

The state machine only uses `idle`, `pending`, `processing` and `failed`. `sent` and `skipped` are allowed by the CHECK but unused.

## 13. email_deliveries (Queue 2, the outbox)

The prepare worker inserts `ready` rows and the send worker claims them.

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | bigint | N | identity | PK |
| user_id | uuid | N | none | FK users(id) ON DELETE CASCADE |
| schedule_id | bigint | Y | none | FK notification_schedule(id) ON DELETE SET NULL |
| slot_type | varchar(10) | N | none | |
| local_date | date | N | none | The user's local date for this send |
| plan_code | varchar(20) | N | none | Plan at send time |
| job_count | smallint | N | 0 | Jobs included in the email |
| total_matches | smallint | N | 0 | **New.** All matches. Free plan shows "total_matches - job_count more" |
| status | varchar(12) | N | 'ready' | **Changed.** CHECK in ('ready','sending','sent','failed','bounced','complained'). `queued` is replaced by `ready` |
| attempts | smallint | N | 0 | **New.** Send attempts by the send worker |
| next_attempt_at | timestamptz | Y | none | **New.** Earliest claim time. Set to now() when prepared, moved forward on retry |
| locked_at | timestamptz | Y | none | **New.** Set when the send worker claims the row |
| provider_message_id | varchar(200) | Y | none | |
| error | text | Y | none | |
| queued_at | timestamptz | N | now() | When the prepare worker created the record |
| sent_at | timestamptz | Y | none | |

Constraints and indexes: UNIQUE `(user_id, slot_type, local_date)` stops double preparation and double sends; partial index `(next_attempt_at) WHERE status = 'ready'` (send claim); partial index `(locked_at) WHERE status = 'sending'` (stuck-row recovery); index `(user_id, queued_at DESC)` for history; index `(provider_message_id)` for bounce webhooks.

## 14. user_job_deliveries

`user_id` uuid (FK users, CASCADE), `job_id` bigint (FK jobs, CASCADE), `delivery_id` bigint (FK email_deliveries, CASCADE), `position` smallint (order inside the email). PK `(user_id, job_id)`: a job is never sent to the same user twice. Index `(delivery_id)`.

Deleting a delivery's rows here is how jobs are "released" when an email fails or is dropped, so they can go out at the next slot.

## 15. subscriptions (flow built later)

id uuid PK; user_id (FK users, CASCADE); plan_id (FK plans); status CHECK in ('active','past_due','cancelled','expired'); provider varchar(20) default 'razorpay'; provider_subscription_id varchar(100) UNIQUE; current_period_start, current_period_end; cancel_at_period_end default false; created_at, updated_at. Indexes `(user_id)`, `(status, current_period_end)`.

## 16. payments

id uuid PK; subscription_id (FK subscriptions, SET NULL); user_id (FK users, CASCADE, NULL for a payment nobody was matched to); provider_subscription_id; email; provider_payment_id varchar(100) UNIQUE (makes webhooks idempotent); amount_paise int CHECK >= 0; currency char(3) default 'INR'; status varchar(20) (CHECK: `captured`, `review` (not applied to a plan), `failed`, `partially_refunded`, `refunded`; a payment only moves up in that order); failure_code, failure_reason, failed_at (for `failed`); last_event_at (Razorpay time of the last event applied); failure_notice_sent_at (claim of the failure email); paid_at; receipt_sent_at (when the receipt email was claimed; null until then); raw_payload jsonb; created_at.

## 17. audit_log

id bigint PK; actor_user_id (FK users, SET NULL); action varchar(100), for example `company.update`; entity_type varchar(50); entity_id varchar(64); before_json, after_json jsonb; created_at. Index `(entity_type, entity_id, created_at DESC)`. The snapshots of rows about a user are emptied when the account is deleted.

## 18. user_jobs

`user_id` uuid (FK users, CASCADE), `job_id` bigint (FK jobs, CASCADE), `is_saved` boolean, `applied_at` timestamptz (NULL if not applied), `created_at`. PK `(user_id, job_id)`, index `(job_id)`. CHECK `ck_user_jobs_marked`: a row is saved, applied, or both. The app deletes it when neither is true any more.

## 22. payment_refunds

`provider_refund_id` varchar(100) PK, `provider_payment_id` varchar(100) (not a foreign key: a refund can arrive before its payment), `payment_id` uuid null (FK payments, SET NULL; set when the payment is known), `amount_paise` int CHECK >= 0, `currency`, `status` (`created`, `processed`, `failed`), `speed`, `event_created_at` (Razorpay's time of the last applied event), `raw_payload` jsonb, `created_at`, `updated_at`. Indexes on `provider_payment_id` and `payment_id`. Kept like payments.

## Seed data

`plans` and `company_types` are listed in their sections above. `roles` is seeded with a starter list. The title keywords are a product decision and should be reviewed; they are matched as phrases against `jobs.title_tsv` with `phraseto_tsquery('english', keyword)`. Seed timestamps are fixed (2026-01-01 UTC) so the rows are stable across migrations. `WidenJobMatching` added Software Engineer and the keywords after the semicolons; `JobSearchApis` added Data / Business Analyst and AI Engineer.

| id | Name | Slug | Sort | Title keywords |
|----|------|------|------|----------------|
| next free | Software Engineer | software-engineer | 5 | software engineer, software developer, software development engineer, sde, sde1, sde2, sde3, swe, application developer, application engineer, staff engineer, principal engineer, member of technical staff |
| 1 | Backend Engineer | backend-engineer | 10 | backend, back end, back-end, server side, .net developer, java developer; java engineer, python developer, python engineer, golang, node.js developer |
| 2 | Frontend Engineer | frontend-engineer | 20 | frontend, front end, front-end, react developer, ui engineer |
| 3 | Full Stack Engineer | full-stack-engineer | 30 | full stack, fullstack, full-stack; web developer, mern |
| 4 | Mobile Engineer | mobile-engineer | 40 | android, ios, mobile engineer, mobile developer |
| 5 | Data Engineer | data-engineer | 50 | data engineer, etl developer, data platform |
| 6 | Data Scientist | data-scientist | 60 | data scientist, machine learning, ml engineer; ai engineer, applied scientist, applied ai, generative ai, artificial intelligence |
| next free | Data / Business Analyst | data-business-analyst | 55 | data analyst, business analyst, product analyst, bi analyst, bi developer, business intelligence, analytics analyst, data analytics, reporting analyst, mis analyst, power bi, tableau |
| next free | AI Engineer | ai-engineer | 65 | ai engineer, ai developer, ai/ml, ai ml, ml engineer, machine learning engineer, mlops, applied ai, generative ai, gen ai, genai, agentic ai, conversational ai, llm, nlp, natural language processing, computer vision, deep learning, prompt engineer, artificial intelligence |
| 7 | DevOps Engineer | devops-engineer | 70 | devops, sre, site reliability, platform engineer, cloud engineer; devsecops, production engineer, reliability engineer |
| 8 | QA Engineer | qa-engineer | 80 | qa engineer, test engineer, sdet, quality engineer, automation engineer; quality assurance |

Companies: `SeedCompanies` and `SeedIndiaHiringCompanies` add a starter list (58 Greenhouse boards, product-based and startups, the last 10 chosen for their jobs in India); admins add, edit or stop more from the UI. The DB tests delete the seeded rows in `PostgresFixture` and add the companies they need, because the fetch worker fetches every active company.

## Foreign key delete behaviour

| Child | Parent | On delete |
|-------|--------|-----------|
| user_preferences, user_roles, user_company_types, notification_schedule, email_deliveries, user_job_deliveries, user_jobs, subscriptions, payments, otp_challenges | users | CASCADE |
| user_roles | roles | RESTRICT |
| job_roles | roles | CASCADE |
| job_roles, user_job_deliveries, user_jobs | jobs | CASCADE |
| jobs | companies | CASCADE |
| user_job_deliveries | email_deliveries | CASCADE |
| email_deliveries.schedule_id | notification_schedule | SET NULL |
| companies.created_by, audit_log.actor_user_id | users | SET NULL |
| payments.subscription_id | subscriptions | SET NULL |
| companies.company_type_id, users.plan_id, subscriptions.plan_id, user_company_types.company_type_id | lookups | RESTRICT (no cascade) |

## Status state machines

```
notification_schedule
  idle --(W1 plans slot / API saves new time)--> pending --(W2 claims)--> processing
  processing --> idle      (email record created, or no jobs, or user inactive)
  processing --> pending   (W2 error, retry with backoff)
  processing --> failed    (3 attempts used) --(next W1 plan)--> pending

email_deliveries
  ready --(W3 claims)--> sending --> sent --(webhook)--> bounced | complained
  sending --> ready    (retry, later next_attempt_at)
  sending --> failed   (3 attempts used; jobs released)
```

## 19. webhook_events

`id` varchar(100) PK (the Razorpay event id from `X-Razorpay-Event-Id`, or `body-` and a hash of the body), `received_at`, `event_type`, `event_created_at` (Razorpay's time), `payment_id`, `status` (CHECK: `received`, `processed`, `ignored`, `failed`), `attempts`, `note` (why ignored or failed), `processed_at`. The row is inserted first, so a second request with the same id is refused; it is marked in the same save as what the event changed. Deleted after `Cleanup:WebhookEventDays` (90).

## 20. admin_alerts

`id` bigint identity PK, `key` varchar(200) unique (for example `fetch-missed:morning:2026-12-14`, `send-late:2026-12-14T09`, `daily-report:2026-12-14`), `subject` varchar(300), `sent_at` timestamptz default now(), index `(sent_at)`. The health monitor (W7) stores the key before it emails the admins; the unique index makes sure one problem is emailed once, even with several servers. The admin Health page lists the latest. Deleted after 90 days by the cleanup (W6).

## 21. app_limits

`key` varchar(50) PK, `value` int CHECK >= 0 (`ck_app_limits_value`), `updated_at` timestamptz default now(). One row per limit the admins changed: `skills_min`, `skills_max`, `locations_max`, `dream_companies_max`. The table starts empty; a key without a row uses the default in `ProfileLimits.Defaults` (3, 6, 2, 20), so a new limit needs no migration of data. The API accepts a value only between `ProfileLimits.Floors` and `Ceilings`. Not deleted by the cleanup.

## 23. job_apis

One row per job source: the boards `greenhouse`, `lever`, `ashby`, `smartrecruiters` and `workday`, and the APIs `adzuna`, `google_jobs`, `jsearch` and `bright_data`. Admins change the first part under Settings; the fetch worker writes the rest.

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| code | varchar(20) | N | none | PK. CHECK in the nine codes |
| is_enabled | boolean | N | true | Off for a board means that no company with that board is read |
| app_id_encrypted, api_key_encrypted | text | Y | none | AES-256-GCM with `Encryption:Key`, tied to the code and field. Adzuna needs an app id too; for Bright Data the app id is the zone, and may be empty. Without a key the API is not used |
| calls_per_run | int | N | 0 | Searches in one fetch run. CHECK >= 0. Seed: adzuna 25, google_jobs 2, jsearch 1, bright_data 55; not used for the boards |
| monthly_limit | int | Y | none | Calls allowed in a calendar month (UTC). CHECK > 0. NULL: no limit. Seed: adzuna 2500, google_jobs 250, jsearch 100, bright_data 5000 |
| next_position | int | N | 0 | Where the next run goes on in the list of searches |
| last_run_at, last_status, last_error | timestamptz, varchar(10), text | Y | none | The last run. CHECK status in ('ok','failed','limit'). `limit`: it stopped at the monthly limit |
| last_calls, last_jobs, last_new_jobs | int | N | 0 | Searches made, jobs in the answers, and new jobs stored in that run |
| consecutive_failures | smallint | N | 0 | Runs in a row in which every search failed. At 3 the admins get an email |
| updated_at | timestamptz | N | now() | |

## 24. job_search_settings

One row (`id` smallint, CHECK `id = 1`) that admins edit. The migration fills in `JobSearchSettings.Defaults`; a test compares the two.

| Column | Type | Seed |
|--------|------|------|
| search_terms | text[] | software developer, software engineer, java developer, full stack developer, backend developer, frontend developer, data engineer, data analyst, devops engineer, machine learning engineer, ai engineer, business analyst, mobile developer, qa engineer |
| countries | text[] | in, us, gb, ca, au, sg, de, nl. For Adzuna, which has one job list per country |
| locations | text[] | India, United States, United Kingdom, Canada, Remote. For Google Jobs, JSearch and Bright Data |
| max_age_days | int | 3. Only jobs posted in this many days are asked for |
| results_per_page | int | 50. Adzuna only; the others return about 10 |
| keep_days | int | 14. A job that no search found again for this long is closed |
| updated_at | timestamptz | now() |

## 25. job_api_calls

`code` varchar(20) (FK job_apis, CASCADE), `month` date (the first day of the month, UTC), `calls` int CHECK >= 0. PK `(code, month)`. Every real call is counted, also retries and the Test button of the admins. The count is raised before the call, in one statement that does nothing when `monthly_limit` is reached, so the workers and an admin together never pass it. Rows of past months stay (at most four a month).

## 26. otp_challenges

One row per emailed confirmation code. The code is never stored. The same table holds the flags: a purpose is unlocked for a user while a row of that purpose has `verified_at` younger than `Otp:FlagMinutes`. There is no flag column on `users`.

| Column | Type | Null | Default | Notes |
|--------|------|------|---------|-------|
| id | uuid | N | gen_random_uuid() | PK. Also the challenge id the app gets and sends back with the code |
| user_id | uuid | N | none | FK users(id) ON DELETE CASCADE. A challenge belongs to the user who asked; another user's verify finds nothing |
| purpose | varchar(30) | N | none | CHECK `ck_otp_challenges_purpose`: `admin_grant`, `admin_remove`, `user_disable`, `users_export`. The list is `OtpPurposes.All` in code |
| code_hash | bytea | N | none | HMAC-SHA256 of `id` and the code, with a key derived from `Jwt:Key` (`fletchwise-otp\|` prefix). Not plain SHA-256, because 6 digits can be guessed from a leaked plain hash at once |
| attempts_left | smallint | N | none | Starts at `Otp:MaxTries` (5). CHECK >= 0. Counted down before the code is compared, in one `UPDATE`, so two requests at once cannot get more tries |
| expires_at | timestamptz | N | none | Created + `Otp:LifetimeMinutes` (10). A new code for the same purpose sets the old one's `expires_at` to now |
| verified_at | timestamptz | Y | none | Set by a right code. Starts the unlocked window (15 minutes) |
| created_at | timestamptz | N | now() | Used for the 1 minute pause and the 5 an hour limit |

Indexes: `(user_id, purpose, created_at DESC)` for the limits and the flag check; `(expires_at)` for the cleanup. Deleted by `DataCleanup` once expired for `Cleanup:OtpHours` (24) and no longer unlocking; see [workers.md](workers.md#w6-data-cleanup). Rows of ended codes stay for that time on purpose, because the hourly limit counts them.
