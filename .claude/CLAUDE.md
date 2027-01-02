# Fletchwisee (job alert app)

Users sign in with Google, save job preferences, and get emails of fresh job openings at the times they choose. Jobs come from job search APIs (Adzuna, Google Jobs, JSearch, Bright Data) and from the public job boards (Greenhouse, Lever, Ashby, SmartRecruiters, Workday) of a company list. Admins manage both.

Stack: React + TypeScript (Vite, nginx) frontend; ASP.NET Core (.NET 8) modular monolith backend; PostgreSQL 16 via EF Core + Npgsql; docker-compose with `frontend`, `backend`, `db`.

## Reference docs (read before changing the area)

- @../docs/backend-architecture.md : projects, rules, migrations, configuration
- @../docs/frontend.md : stack, screens, layout, mocked parts, UI tests
- @../docs/schema.md : all 26 tables, constraints, indexes, migrations, status flows
- @../docs/workers.md : W0 to W3 behaviour, claim SQL, failure handling, tests, build order
- @../docs/job-sources.md : the job sources: where each key comes from, limits, fetch times, changing a key
- @../docs/flows.md : end-to-end flows, Mermaid diagrams, state machines, crash recovery map, planned user flows
- @../docs/deploy-aws.md : the UAT server (AWS, branch `aws-deploy`): setup, secrets, how a deploy runs
- @../docs/deploy-prod.md : the production server (Hostinger VPS, branch `main`, `https://fletchwisee.tech`): credentials, server setup, backups, rollback

Branches: feature branch, pull request into `dev`, merge `dev` into `aws-deploy` (UAT deploys), then `aws-deploy` into `main` (production deploys, after approval in the GitHub environment `production`). `main` is the production branch: never push an untested change straight to it.

Keep these in step with the code. If you change a table, a migration, a worker's behaviour, a config key or a UI screen, update the matching doc in the same change.

## Layout

```
backend/src/JobAlert.Api            Web API (Program.cs, /health, Auth/, Profile/, Controllers/)
backend/src/JobAlert.Core           Entities only; no EF/Npgsql types
backend/src/JobAlert.Infrastructure AppDbContext, Configurations/, Migrations/
backend/src/JobAlert.Workers        Recovery/ Fetch/ Prepare/ Send/
backend/tests/                      xUnit
frontend/                           Vite React-TS app
docs/                               design docs
```

## Key rules

- All database access goes through EF Core with Npgsql. Prefer LINQ, `ExecuteUpdateAsync` and `SaveChangesAsync`. Use raw SQL (parameterised) only where they cannot do it: `FOR UPDATE SKIP LOCKED`, advisory locks, `unnest`, `phraseto_tsquery` and `ON CONFLICT`.
- Mapping lives in `IEntityTypeConfiguration<T>` classes, not data annotations. Names are snake_case through `UseSnakeCaseNamingConvention()`.
- Enum-like columns are `varchar` plus a CHECK constraint, not Postgres enums.
- All timestamps are `timestamptz` (UTC) and `DateTimeOffset`. In workers use the database clock.
- Never edit a committed migration. Add a new one with `dotnet ef migrations add <Name> --project src/JobAlert.Infrastructure --startup-project src/JobAlert.Api` from `backend/`. If it changes a CHECK over existing rows, convert the data in the migration and make `Down` reverse it.
- Workers never call each other; they communicate only through tables (Queue 1 `notification_schedule`, Queue 2 `email_deliveries`). Each loop iteration creates its own DI scope and DbContext and catches all exceptions.
- DB tests use Testcontainers PostgreSQL, never the EF in-memory provider.
- nginx sends a Content-Security-Policy (`frontend/security-headers.conf`). A new outside script, font, frame or API is blocked until its address is added there; see [frontend.md](../docs/frontend.md#security-headers).

## Naming traps

- Entity `JobRole` is the `roles` table. The `job_roles` table is entity `JobRoleMatch`.
- `email_deliveries.status` is `ready, sending, sent, failed, bounced, complained`. There is no `queued` any more.

## Current status

- Done: schema (26 tables, 26 migrations (PaymentEventsFailuresRefunds and WidenPaymentStatus added last): OtpChallenges and AllowAdminGrantOtp added last; InitCore, JobsAndCompanies, Notifications, BillingAndAudit, WorkerOutbox, PasswordSignIn, ProfileAndDashboard, RemovePasswordSignIn, BillingWebhook, UpdatePlanPrices, UpdateFreeJobsPerEmail, ClearGoogleIdPlaceholders, PaymentReceiptSentAt, AllowOnDemandSlot, AdminAlerts, SeedCompanies, WidenJobMatching, AppLimits, BillingCheckouts, SeedIndiaHiringCompanies, JobSearchApis, JobSources2); recovery migrations plus statements A to C; `/health`.
- Done: `SendWorker` and `SendProcessor` (W3), `IEmailSender` with the Brevo SMTP sender (MailKit), the three HTML email templates and renderer, `GET /api/admin/settings` (read-only, admins only, secrets masked).
- Done: place and word matching shared by the emails and the dashboard: `PlaceNames` (a state finds its cities, a city its old name) and `ExcludedWords` (whole words), in Infrastructure/Jobs. Change matching there, not in one of the two. An email has at most `Prepare:MaxJobsPerEmail` (40) jobs; W3 sends until nothing is due, emails with jobs and paid plans first.
- Done: Google sign-in in the API (`JobAlert.Api/Auth/`): `POST /api/auth/google`, `POST /api/auth/logout`, `GET /api/me`. Session is a JWT in an httpOnly cookie. Every new endpoint needs a session unless marked `[AllowAnonymous]`; admin ones add `[Authorize(Roles = "admin")]`.
- Google is the only sign-in. Password sign-in was built and then removed on purpose (`RemovePasswordSignIn`); do not add it back without asking. Accounts made with a password have no `google_sub` and get one at their first Google sign-in, by email.
- Done: `FetchWorker` and `FetchProcessor` (W1), `IJobSource` with the Greenhouse client, and recovery statement F.
- Done: `PrepareWorker` and `PrepareProcessor` (W2). EF Core LINQ only, no raw SQL, not even for the claim. It loads the data of a whole batch at once and matches in memory; do not query per user.
- Done: recovery D and E (stuck `sending` emails, stale `ready` emails), in `StartupRecoveryService`. Statements A, B and D are in `StuckWorkRepair` and also run before every W2 and W3 run.
- Done: Google sign-in in the frontend (`src/auth/google.ts`, `src/api/auth.ts`, `SignInCard`). The client id is `VITE_GOOGLE_CLIENT_ID`, read at build time.
- Done: onboarding and the user dashboard, API and screens (`JobAlert.Api/Profile/`, `DashboardController`, `src/api/dashboard.ts`, `App.tsx`). One call, `GET /api/dashboard`, loads everything, and signing in returns the same; only "Show more jobs" makes another (`GET /api/jobs`). Jobs that do not match are listed as "Beyond your search" and never emailed. A job that does not say its work mode is `unknown` and matches Hybrid and Onsite (`WorkModeClassifier.ModesFor`). Keep it that way: add new data to `DashboardReader` and its query-count test, not to a new call. Phone numbers are encrypted with `Encryption__Key`.
- Done: the admin pages on the API (`src/api/admin.ts`): health, catalog (companies, roles), users, plans, the activity log and insights. They open only for `user.role === 'admin'`, and load as a separate file. Page addresses are in `src/lib/navigation.ts` (no router library).
- Frontend: no sample user and no made-up data in the app. `SAMPLE_JOBS` and `SAMPLE_ROLES` are test data only.
- Switched off: the resume features, with `VITE_RESUME_ENABLED` (`src/lib/features.ts`). Put new on/off settings there too.
- Done: admin companies, roles and health APIs (`JobAlert.Api/Admin/`, `Admin*Controller`): companies list, add, edit, delete, reset failures, check slug; roles with keyword editing that rebuilds the matches of the last 48 h; a health report with an attention list. Every change is audited in `audit_log`. `JobRoleMatcher` (`Infrastructure/Jobs`) holds the role-match SQL.
- Done: admin users and activity APIs (`UserAdmin`, `ActivityAdmin`). An admin cannot lock themselves out; the phone number never leaves the API.
- Done: admin payments list (`PaymentAdmin`, `GET /api/admin/payments`), newest first with the user and plan, filtered by status; shown under Plans & billing.
- Done: plans from the database. `GET /api/dashboard` returns `billing.plans` (price and limits of every active plan); the frontend reads them with `usePlans()` (`data/plans.ts`), so a plan is changed in the `plans` table only.
- Done: deleting an account ends its Razorpay subscription first (`BillingService.EndSubscriptionsForDeletionAsync`, `CancelNowAsync`); nothing is deleted if Razorpay refuses, unless Razorpay says the subscription is already over (`GetStatusAsync`), so a lost webhook cannot block the deletion.
- Done: policy pages (`LegalPage`, `/legal/terms|privacy|refunds|contact`) for Razorpay, linked from the sign-in footer and the payment page. Business details from `Business__*` in `.env` (`lib/business.ts`).
- Done: on-demand emails for Premium (`OnDemandAlerts`, `POST /api/me/alerts/now`): sets the user's `on_demand` schedule row to pending, and W2 and W3 send it like a slot. One a day; nothing is sent without new jobs. The Alerts tab has the button.
- Done: alert times for paid plans. The dashboard returns `alertSlots`; the Alerts tab lets a plan with more times a day choose them (saved through `PUT /api/me/details`). Switching off a pending time sets it idle.
- Done: billing with Razorpay payment pages (payment links), no subscriptions (`JobAlert.Api/Billing/`: `RazorpayWebhook`, `PaymentEventHandlers`; `BillingController` has only the webhook; `Infrastructure/Billing/`, `BillingExpiryWorker`). The webhook gives plans, never the browser: `payment.captured` is matched by payer email and amount and gives 30 days without renewal; `payment.failed` is stored, emailed to the payer (`PaymentFailureNotices`) and alerted to admins (`HealthMonitor`), and never changes the plan; `refund.*` events are recorded in `payment_refunds` only (no plan change yet). Every event is kept once in `webhook_events` (claimed by its id first, so repeats do nothing; a payment only moves up in rank, so out-of-order events are safe). Tick those six events in Razorpay. Receipts show GST only with `Billing__Gstin`. Details in the Billing section of backend-architecture.md.
- Done: an alert that finds no new job still sends an email that says so (`Prepare:SendWhenNoJobs`, default true, in `appsettings.json`; `empty.html`), for slots and on-demand requests, once per slot and day. A free email has a "See plans" button to `{App:PublicUrl}/dashboard/plan` (`UnsubscribeLinks.PlansUrl`), and its "+N more" is the real count of hidden matches. Do not show invented job counts.
- Done: unsubscribe. `UnsubscribeLinks` (Infrastructure/Email) signs the user id; the link is in every email footer and the `List-Unsubscribe` headers; `POST /api/unsubscribe` (no session) and the `/unsubscribe` page. Switching alerts back on resubscribes. The page then asks why (`users.unsubscribe_reason`, `unsubscribe_note`), for the admin's users download. The send worker sends nothing without `App:PublicUrl`.
- Done: the Brevo webhook (`POST /api/webhooks/brevo?key=`, `BrevoEvents`): bounces mark the email, a dead address also pauses the user's alerts, spam complaints and Brevo unsubscribes also unsubscribe the user. Off without `Email__WebhookKey`.
- Done: rate limits (`Auth/RateLimits.cs`): 300 a minute per user or address, 20 for sign-in and unsubscribe per address, 10 board checks per admin, 5 subscription starts per user; health checks and the Brevo and Razorpay webhooks are exempt. Add `[EnableRateLimiting(...)]` to any new endpoint that calls an outside service or works without a session.
- Done: admin alerts by email (`Workers/Alerts/AdminAlerts`), from the fetch worker when a company reaches the failure limit, every company failed, or a run crashed. Once per problem, never stops the run.
- Done: admin repair actions (`AdminActions`): run a fetch slot again (`Workers/Fetch/ManualFetch`, same lock) and prepare a failed email again through the normal queue. Both audited; refusals give the reason. An older failed email is refused while today's email of its slot is still to come.

- Done: payment receipts (`Workers/Billing/PaymentReceipts`, run every minute by `ReceiptWorker`): one email per captured payment, claimed through `payments.receipt_sent_at` so it is never sent twice.
- Done: styled admin emails and receipts. `Send/NoticeEmail` with `notice.html` builds every email that is not a job alert, from blocks; callers pass plain text. `AdminAlerts.SendAsync` takes an `AdminProblem` (subject, summary, what to do, details); `Alerts/DailyReport` writes the daily report. Use these for a new email, do not write HTML by hand.
- Done: data cleanup (`Workers/Housekeeping/DataCleanup`, once a day by `CleanupWorker`): deletes closed jobs after 30 days, finished emails after 180, fetch runs after 90, activity after 365, webhook ids after 30; payments, users and saved jobs are never deleted. Keep periods are in `Cleanup`.
- Done: paid plan choice in onboarding: Pro or Premium can be chosen on the plan step; the All set step leads to that plan's payment page (`/dashboard/plan`). The account stays on Free until Razorpay confirms the payment.
- Done: admin monitoring (`Workers/Alerts/HealthMonitor`, every 5 minutes by `MonitorWorker`, W7): emails the admins once per problem (key stored in `admin_alerts`) when a slot's fetch did not run, a run is stuck, alerts or emails wait too long, many emails fail, or the API has many server errors (`ApiErrorMiddleware` records them in `ApiErrorLog`); a daily report on the three slots at 21:00. `/api/health` checks the database, for an outside uptime monitor. An alert that reached no admin is released and retried on the next check.
- Done: starter companies. `SeedCompanies` (data only) adds 48 product-based and startup companies with a Greenhouse board (each checked against the board API), so a new install has jobs to fetch; `SeedIndiaHiringCompanies` adds 10 more that have open jobs in India, because the first list is mostly US and European and users who want India got few matches. Existing names and slugs are left alone. The DB tests clear them in `PostgresFixture` and add their own. There are no Service-based or GCC companies, because those firms mostly do not use Greenhouse; their jobs come from the job search APIs.
- Done: admin-set profile limits (`ProfileLimits`, `LimitsAdmin`, `AdminLimitsController`, table `app_limits`): fewest and most top skills, most preferred cities, most dream companies (default 20, it was a fixed 8). `GET` and `PUT /api/admin/limits`, audited as `limits.update`; the "Profile limits" part of the admin Settings tab; `GET /api/dashboard` carries `limits` (read in the same statement, no new query) and the forms use them through `useProfileLimits()` (`data/limits.ts`). `ProfileWriter` enforces them; `SaveDetailsRequest` only keeps the fixed ceilings. Add a new limit to `ProfileLimits`, not to a form.
- Done: job search APIs next to the job boards. `IJobSearchApi` (Core) with `AdzunaApi`, `GoogleJobsApi` (SerpApi), `JSearchApi` (RapidAPI) and `BrightDataApi` (Google Jobs through Bright Data's SERP API) in `Infrastructure/Jobs/Search`; `Workers/Fetch/JobApiFetch` asks them at the end of every W1 run, through `JobStore`, which the boards use too. Keys (encrypted, `ApiKeyProtector`), on/off switches, searches per run and what is searched are in `job_apis` and `job_search_settings`, seeded by the `JobSearchApis` and `JobSources2` migrations and changed only by admins (`JobSearchAdmin`, `/api/admin/job-search`, `/api/admin/job-apis/{code}`, the admin Settings tab). Never log a request to these APIs, and never log or audit a key. A key is returned in one place only: `ApiKeyAccess` (`POST /api/admin/job-apis/keys`), for a single-use code emailed to the admin (`KeyCodes`). The only filter is `JobRoleMatcher.TitlesWithRoleAsync`: a found job is kept when its title matches a role; do not add others without asking. Their companies have `ats_type` `api` and the type Other, which matches every user, until an admin gives them a type. Never name a job source (Adzuna, JSearch, Google Jobs, Bright Data, a job board) in an email or on any user page; the dashboard API does not send it. Only admin pages name them.
- Done: a monthly budget per job search API. `job_apis.monthly_limit` (null: none) and `job_api_calls` (one row per API and UTC month). Every call to a search API, also the admin's Test and each retry, goes through `JobApiBudget`; at the limit the API is skipped with the status `limit` and "Monthly limit reached", which is not a failure. The first values are in `JobApi.Defaults`; keep them equal to the migration (a test compares).
- Done: five kinds of job boards, `IJobBoard` in `Infrastructure/Jobs/Boards` (`GreenhouseJobSource` too), chosen by `companies.ats_type` through `JobBoards`, the registered `IJobSource`. SmartRecruiters and Workday need one more call for each job's details, so `BoardDetails` reads them only for new jobs whose title matches a role, at most 60 per company and run, 6 at once; the other listed jobs that are stored come back as `JobSourceResult.StillOpen`. `Workers/Fetch/FoundBoards` reads the apply links of the jobs the APIs find and gives companies their board (`BoardLink.Parse`); it never changes `is_active` and leaves a board that works. Workday hosts are checked (`BoardLink.IsWorkdayHost`), so no other host is ever called.
- Done: confirmation codes (OTP) for risky admin actions (`JobAlert.Api/Otp/OtpService`, `OtpController`, table `otp_challenges`). `POST /api/otp/send`, `POST /api/otp/verify`, `GET /api/otp/status`: one set of calls for every purpose. Each purpose is its own flag, unlocked for 15 minutes after a right code. The list of purposes is `OtpPurposes` (Core, `OtpChallenge.cs`) and, in the app, `OTP` (`src/api/otp.ts`); today `admin_grant` (Make admin), `admin_remove` (Remove admin) and `user_disable` (Disable user), all required inside `UserAdmin.UpdateAsync`. The server enforces the flag (403 with `code: otp_required`), the app only shows `OtpDialog` through `useOtpGate()`. To protect another action, follow "Adding a purpose" in backend-architecture.md. Never log or audit a code. Cleanup is in `DataCleanup`.
- Done: payments through Razorpay payment pages or links (`VITE_PAYMENT_LINK_PRO`, `VITE_PAYMENT_LINK_PREMIUM`, `lib/paymentLinks.ts`): Upgrade asks the user to pay with their sign-in email, then opens the page. `payment.captured` without a subscription (`BillingService.PaymentPageAsync`) gives the plan whose price equals the amount to the user with the payer's email, for 30 days, stored as a cancelled subscription so it expires by itself and nothing is asked of Razorpay. Other emails or amounts are kept as `review` for an admin.
- Done: two servers, both deployed from GitHub over SSH (images built on the runner, no registry): UAT on AWS from `aws-deploy` (`deploy-aws.yml`) and production on a Hostinger VPS at `https://fletchwisee.tech` from `main` (`deploy-prod.yml`, `PROD_*` variables, approval in the environment `production`). One `Caddyfile` for both, its address from `SITE_ADDRESS`. Everything about it is in deploy-prod.md.

## Commands

```bash
cd backend
dotnet build
dotnet test
dotnet run --project src/JobAlert.Api          # http://localhost:8080/health
cd ../frontend && npm ci && npm run dev
docker compose up --build                       # from the repo root, after cp .env.example .env
```

CI: `.github/workflows/tests.yml` runs on every pull request (and on pushes to main and dev). Backend job: build, then `dotnet test` for every project under `backend/tests/`, so a new test project is picked up without editing the workflow. Frontend job: lint, test, build. The Postgres tests need Docker (GitHub runners have it). Without Docker, start a Postgres 16 yourself and set `TEST_POSTGRES_CONNECTION` to its admin connection string (for example `Host=localhost;Port=5433;Username=postgres;Password=...;Database=postgres`) before `dotnet test`.

Dev database: `localhost:5433`, database `jobalert` (see `appsettings.Development.json`). Set `Workers__Enabled=true` to run migrations and recovery at startup.
