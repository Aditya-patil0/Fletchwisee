# Backend architecture

ASP.NET Core (.NET 8) modular monolith. PostgreSQL 16 through EF Core and Npgsql. One deployable (`JobAlert.Api`) that also hosts the background workers.

## Solution layout

```
backend/
  JobAlert.sln
  Dockerfile
  dotnet-tools.json                dotnet-ef 8.0.11 (local tool)
  src/
    JobAlert.Api                   Web API: Program.cs, /health, /api/health, Monitoring/ (server errors for the admin alerts)
      Auth/                        Google sign-in, session cookie, admin role, client address
      Profile/                     Dashboard reader, profile writer, phone encryption
      Admin/                       Admin services: companies, roles, health, users, activity, insights, repair actions, profile limits, job search APIs, audit helper, paging
      Email/                       The Brevo webhook events
      Otp/                         OtpService (send, verify, flag check), OtpOptions: emailed confirmation codes
      Controllers/                 Auth, Me, Dashboard, Unsubscribe, BrevoWebhook, AdminSettings, AdminCompanies, AdminRoles, AdminHealth, AdminInsights, AdminActions, AdminUsers, AdminActivity, AdminLimits, AdminJobSearch, Billing, Otp
    JobAlert.Core                  Domain entities (no Npgsql or EF dependencies)
      Entities/                    One class per table; JobRoleMatch is the job_roles table
    JobAlert.Infrastructure        EF Core / Npgsql
      DependencyInjection.cs       AddInfrastructure: AddDbContext + UseSnakeCaseNamingConvention
      Jobs/                        Greenhouse client, role matching, places; Boards/ has the other job boards, Search/ the job search APIs
      Security/                    AES encryption of phone numbers and API keys
      Persistence/
        AppDbContext.cs            DbSets; applies all IEntityTypeConfiguration from the assembly
        Configurations/            Core / Jobs / Notifications / BillingAndAudit configurations
        Migrations/                Committed EF Core migrations and the model snapshot
    JobAlert.Workers               W0 recovery and the W1 to W3 background workers
      Recovery/  Fetch/  Prepare/  Send/
  tests/
    JobAlert.Core.Tests            xUnit (placeholder)
    JobAlert.Api.Tests             xUnit, endpoints through WebApplicationFactory<Program>, with Postgres
    JobAlert.Workers.Tests         xUnit, the workers with Postgres, email templates, and an end-to-end run of fetch, prepare and send
```

Project references: `Api -> Core, Infrastructure, Workers`; `Infrastructure -> Core`; `Workers -> Core, Infrastructure`. Core references nothing.

## Rules

- **Core stays provider-free.** Database-specific types live in Infrastructure. For example `jobs.title_tsv` (`NpgsqlTsVector`) is a shadow property configured in `JobConfiguration`, not a property on `Job`.
- **Mapping in configuration classes**, one `IEntityTypeConfiguration<T>` per entity, grouped by migration group in four files. No data annotations.
- **Naming.** `UseSnakeCaseNamingConvention()` maps PascalCase to snake_case. Constraint names are explicit: `ck_<table>_<what>`. Index, FK and PK names come from the convention (`ix_`, `fk_`, `pk_`).
- **Entity vs table names to watch:** `JobRole` is `roles`; `JobRoleMatch` is `job_roles`; `UserRole` is `user_roles`; `UserPreferences` is `user_preferences`.
- **Time.** Use `DateTimeOffset` in C#, `timestamptz` in SQL. In workers prefer the database clock (`now()`, or `DateTimeOffset.UtcNow` inside an `ExecuteUpdateAsync` expression, which Npgsql translates to `now()`).
- **DbContext lifetime.** Scoped. `BackgroundService` is a singleton, so inject `IServiceScopeFactory` and create a new scope per loop iteration.
- **Read-only queries** use `AsNoTracking()`. Pass the `CancellationToken` to every EF call.
- **Raw SQL** only where LINQ cannot express the feature: `FOR UPDATE SKIP LOCKED`, advisory locks, `unnest`, `phraseto_tsquery`, `ON CONFLICT`. Always parameterised. The prepare worker (W2) uses none.
- **Tests that touch the database** use Testcontainers PostgreSQL, never the EF in-memory provider.

## Migrations

Run from `backend/`:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/JobAlert.Infrastructure --startup-project src/JobAlert.Api
dotnet ef database update --project src/JobAlert.Infrastructure --startup-project src/JobAlert.Api
dotnet ef migrations has-pending-model-changes --project src/JobAlert.Infrastructure --startup-project src/JobAlert.Api
```

- Migrations are committed and applied at startup by `StartupRecoveryService` (only when `Workers:Enabled` is true).
- Never edit a migration that is already committed. Add a new one.
- When a migration changes a CHECK constraint over existing rows, add `migrationBuilder.Sql(...)` to convert the data first (see `WorkerOutbox`), and make `Down` reverse it.
- `dotnet ef migrations remove` connects to the database to check whether the migration was applied. If the database is unreachable and the migration was never applied, delete the migration's `.cs` and `.Designer.cs` files by hand, then check that `AppDbContextModelSnapshot.cs` has no leftover changes from it (`git diff`).
- The dev connection string is in `appsettings.Development.json` (`localhost:5433`, database `jobalert`). Start a throwaway Postgres 16 on port 5433 to test a migration upgrade and rollback.

## Configuration

| Setting | Source |
|---------|--------|
| `ConnectionStrings:Default` | `ConnectionStrings__Default` |
| `App:PublicUrl` | `App__PublicUrl`. The address users open, for example `https://fletchwisee.example`. The unsubscribe link in every email starts with it; without it the send worker sends nothing |
| `RateLimits` | `appsettings.json`: `PerMinute` 300 (every request, per user or per address without a session), `SignInPerMinute` 20 (Google sign-in and unsubscribe, per address), `SlugChecksPerMinute` 10 (the admin board check), `OtpPerMinute` 10 (confirmation code calls, per user), `SubscribesPerMinute` 5 (starting a paid plan, per user). See [Rate limits](#rate-limits) |
| `Proxy:TrustedNetworks` | `Proxy__TrustedNetworks`, comma-separated networks such as `172.16.0.0/12`. Only proxies there may name the client's address. Empty means only this computer. docker-compose sets the private networks, because nginx connects from one |
| `Proxy:Hops` | `Proxy__Hops`, 1. The number of proxies in front of the API. With a load balancer before nginx: 2, and add its network |
| `SITE_ADDRESS` | `SITE_ADDRESS` in the server's `.env`. Not read by the app: it is read by Caddy (`docker-compose.aws.yml` passes it to the `Caddyfile`). The site's address without `https://`, for example `fletchwisee.tech`; Caddy gets the certificate for it. Left out on the UAT server, which then uses its own address |
| `Google:ClientId` | `Google__ClientId`. Until it is real, sign-in returns 503. Docker also builds it into the frontend, so rebuild after changing it |
| `Jwt:Key` | `Jwt__Key`. Secret, at least 32 characters. The app does not start with a short key or the dummy one. Changing it signs everyone out, and makes the unsubscribe links in emails already sent stop working (their signature is derived from it) |
| `Jwt:LifetimeDays` | `appsettings.json`, 7. How long a session lasts |
| `Encryption:Key` | `Encryption__Key`. Secret, 32 random bytes in base64. Encrypts phone numbers and the keys of the job search APIs. The app does not start without it. Keep it safe: with another key, saved numbers cannot be read any more, and the API keys must be entered again |
| `Admin:Emails` | `Admin__Emails`, comma-separated. These users become admin when they sign in |
| `Email` (Brevo SMTP: host, port, security, `FromAddress`, `FromName`, `MessageIdDomain`) | `appsettings.json`. Secrets `Email__Smtp__Username`, `Email__Smtp__Password`, and `Email__WebhookKey` (the secret in the Brevo webhook address; empty switches the webhook off; masked in the admin settings) |
| `Otp` (`LifetimeMinutes` 10, `MaxTries` 5, `FlagMinutes` 15, `PauseSeconds` 60, `MaxPerHour` 5) | `appsettings.json`. The confirmation codes; see [Confirmation codes](#confirmation-codes-otp). `Cleanup:OtpFlagMinutes` must equal `Otp:FlagMinutes` |
| `Workers:Enabled` | `Workers__Enabled`. Workers, recovery and automatic migrations run only when true |
| `Razorpay` (`KeyId`, `KeySecret`, `WebhookSecret`, `Plans:pro`, `Plans:premium`, `Plans:pro_yearly`, `Plans:premium_yearly`) | `Razorpay__...` in `.env`. Payments are off until the three secrets are real, not the `dummy-` ones. `Plans` holds the Razorpay plan id of each plan; a plan left empty cannot be bought and is hidden in the app |
| `Billing` (`Gstin`, `LegalName`, `Address`, `State`, `RazorpayFeeInr`) | `Billing__...` in `.env`; Docker fills `LegalName` and `Address` from `Business__Name` and `Business__Address`. Leave `Gstin` empty until the business is registered for GST: receipts then show no tax split. `State` decides CGST + SGST or IGST. `RazorpayFeeInr` (default 4) is only used for the admin's "Where each payment goes" |
| `Fetch`, `Greenhouse`, `JobApis`, `Prepare`, `Send`, `Recovery`, `Cleanup`, `Monitor` | `appsettings.json`. Details in [workers.md](workers.md) |

`VITE_RESUME_ENABLED` is for the frontend only; see [frontend.md](frontend.md#switching-features-on).

**Startup warnings.** Where the workers run (and not in Development) the app logs a warning for settings that are only right on a developer's computer: an empty or placeholder `Email:MessageIdDomain` (`localhost`, `example.com`), an empty `Email:WebhookKey`, an empty or `localhost` `App:PublicUrl`, and repeated `Fetch:SlotTimes`. It still starts. Code: `Monitoring/ConfigurationWarnings`. The admin settings page also masks any setting whose name ends in `Key`, `Secret`, `Password` or `Token`.

**Not in the configuration:** the keys, switches and searches of the job search APIs and the profile limits. Admins change them in the app, and they are in the database (`job_apis`, `job_search_settings`, `app_limits`).

`.env` is gitignored; `.env.example` lists every variable with dummy values. With workers disabled (API only), neither migrations nor recovery run.

## Sign-in

Google only. Password sign-in existed for a while and was removed (migration `RemovePasswordSignIn`). Code is in `JobAlert.Api/Auth/`; the sequence is in [flows.md](flows.md#sign-in-and-onboarding).

- **Google token.** The signature, issuer, audience (`Google:ClientId`) and expiry are checked, and Google must have verified the email.
- **Finding the user.** By `google_sub`, never by email. A different Google account with an email that is already in use gets 409. The exception is an account made when password sign-up existed: it has no `google_sub`, and its owner proved the email then, as Google does now, so Google is added to it at the first Google sign-in.
- **Session.** A JWT with only the user id, in the cookie `fletchwisee_session`: httpOnly, SameSite=Strict, and Secure outside Development. SameSite is also the protection against CSRF, so do not loosen it.
- **Checked on every request.** The user is read from the database each time. Disabling a user or removing the admin role works at once.
- **Logout** clears the cookie. A copied token stays valid until it expires.
- **Closed by default.** Every endpoint needs a session unless it is marked `[AllowAnonymous]`. Admin endpoints add `[Authorize(Roles = "admin")]`.
- **First admin.** Put the email in `Admin__Emails` and sign in. Removing it from the list later does not remove the role.
- **Client address.** nginx adds the address it sees to the end of `X-Forwarded-For`. The API uses that entry, and only when the request comes from a network in `Proxy:TrustedNetworks`; anything the client wrote itself is ignored. The rate limits use it through `GetClientAddress()`, which counts IPv6 addresses per /64 network. If the proxy settings do not fit the deployment, either all users share one limit or clients can make up addresses, so check them when the setup changes.
- **Sign-in is rate limited** per client address; see [Rate limits](#rate-limits).

## Rate limits

`Auth/RateLimits.cs`, with ASP.NET Core's rate limiter, in fixed one-minute windows. Over a limit the API answers 429 "Too many requests" with `Retry-After: 60`, and the app shows that message.

| Limit | Counts per | Default a minute | Applies to |
|---|---|---|---|
| `PerMinute` | signed-in user, or client address without a session | 300 | every request except `/health`, `/api/health` and the Brevo and Razorpay webhooks |
| `SignInPerMinute` | client address | 20 | `POST /api/auth/google`, `POST /api/unsubscribe`, which need no session |
| `SlugChecksPerMinute` | admin | 10 | `POST /api/admin/companies/check-slug`, which calls the job board service each time, `POST /api/admin/job-apis/{code}/test`, which makes one real search, and the two calls that show the saved keys |
| `SubscribesPerMinute` | user | 5 | `POST /api/billing/subscribe`, which creates a Razorpay subscription each time |
| `OtpPerMinute` | user | 10 | every call of `/api/otp` (policy `RateLimits.Otp`); each `send` emails a code. Separate from the per purpose limits of the codes themselves |

- **Per user, not per address,** once signed in, so people behind one office or mobile network address do not share a limit. The limiter runs after authentication for this.
- **In memory.** The counts are per instance and start again on a restart. With several instances, each allows the full amount.
- **Exempt:** health checks, which monitors call all the time, the Brevo webhook, which has its own key and sends bursts when many emails bounce, and the Razorpay webhook, which is proven by its signature.

To get a client id: Google Cloud console, APIs & Services, Credentials, Create OAuth client ID, type "Web application". Add the site's address as an authorized JavaScript origin (`http://localhost` and `http://localhost:5173` for local work). No client secret is needed.

## Billing

Paid plans use Razorpay Subscriptions, monthly or yearly. Code: `JobAlert.Api/Billing/BillingService.cs`, `Controllers/BillingController.cs`, `JobAlert.Infrastructure/Billing/` (`RazorpayClient`, `PlanChanger`, `SubscriptionExpiry`) and `JobAlert.Workers/Billing/BillingExpiryWorker`. The checkout is our own page ([frontend.md](frontend.md#payment-page)) that opens Razorpay's window.

- **The webhook changes the plan, nothing else does.** The browser only learns that a payment went through; `POST /api/billing/razorpay/webhook` is what gives the plan. Its signature (`X-Razorpay-Signature`, HMAC SHA256 of the raw body with `Razorpay:WebhookSecret`) is checked first, with a constant-time comparison. A bad one gets 400 and changes nothing.
- **Who paid.** `POST /api/billing/subscribe` creates the subscription at Razorpay with the user's id and the plan code in its notes, so the webhook knows. If a subscription has no user id (a link made in the Razorpay dashboard), the payer's email is matched to `users.email`.
- **Events.** `subscription.activated` and `subscription.charged` give the plan and set the period; `subscription.halted` and `.pending` mark `past_due` (the plan stays during the grace period); `subscription.cancelled` and `.completed` mark `cancelled` (the plan stays until the paid period ends). Other events are ignored.
- **Payments from a payment page or link.** `payment.captured` with no subscription behind it (`BillingService.PaymentPageAsync`): the user is the one whose `users.email` equals the payer's email, the plan is the active paid plan whose price times 100 equals the amount (399 Pro, 799 Premium). It stores a `cancelled` subscription of `PaymentPageDays` (30) days with `provider_subscription_id` `page_<payment id>`, so there is no renewal: `SubscriptionExpiry` returns the user to Free at the end, and nothing is ever asked of Razorpay for it (disabled users, account deletion and cancel all skip a cancelled row). Paying the same plan again while it runs adds 30 days after the end. A payment from another email, or of another amount, is stored as `review` like any unmatched one. Razorpay setup: Settings > Webhooks, URL `{App:PublicUrl}/api/billing/razorpay/webhook`, the secret `Razorpay__WebhookSecret`, event `payment.captured`. The Razorpay keys must be real, or the endpoint answers 503. The same payment id is never stored twice.
- **Safe to repeat.** `webhook_events` keeps each event id, and `payments.provider_payment_id` is unique, so a repeated event or payment changes nothing. The event id, the rows and the plan change are saved together. `activated` and `charged` of a new plan often arrive at the same moment and store the same subscription; the one that comes second is applied again, so its payment is not lost. An event that changed nothing (for example, a plan that is not set up) is not remembered, so Razorpay can deliver it again later. The body is limited to 256 KB, because the endpoint is anonymous.
- **Prices.** `plans.price_inr` is the price (Pro 399, Premium 799). A payment must equal it times 100 paise, so the Razorpay plan (`Razorpay__Plans__pro`, `__premium`) has to be created at the same amount. Razorpay plans cannot be edited: when a price changes, create a new plan in the Razorpay dashboard and put its id in the settings. Payments of subscriptions that still run on the old plan do not match the new price, so they are stored with status `review` and give no plan.
- **Yearly plans.** A yearly plan costs `RazorpayOptions.YearlyPriceMonths` (10) months of the monthly price, so two months are free: Pro ₹3,990, Premium ₹7,990. Each has its own Razorpay plan, with a yearly period at that amount, in `Razorpay__Plans__pro_yearly` and `__premium_yearly`. A plan without one is sold monthly only, and the dashboard's `billing.availableYearlyPlans` leaves it out, which hides the app's Yearly switch when the list is empty. `subscribe` takes `period: "yearly"`; the subscription notes say `pro_yearly`, the webhook maps the plan id back to `pro` and checks the yearly amount. The subscription runs 10 cycles (ten years) instead of 120. The dashboard tells the period of a running plan by its length (`subscription.period`).
- **AutoPay.** A Razorpay subscription is the AutoPay mandate: the user approves it once with UPI, a card or net banking, and it renews until cancelled. Razorpay sends the notice before each charge that the RBI rules ask for (`customer_notify`).
- **GST.** Prices include 18% GST (`GstSplit` in Core splits a price into the value before tax, CGST and SGST, in paise that add up exactly). Receipts show the split only once `Billing__Gstin` is set; until then they show the price alone. A buyer whose city names another state than `Billing__State` gets IGST; an unknown state is taxed as inside it. The seller name and address on the receipt are `Business__Name` and `Business__Address` (passed as `Billing__LegalName` and `Billing__Address`). `Billing__RazorpayFeeInr` (4) is only for the admin's table of where each payment goes. Check both with your CA and the Razorpay dashboard: the receipt is not a numbered GST tax invoice.
- **Wrong amount or unknown payer.** A payment that is not the plan's price, or that no user can be found for, is stored with status `review` and gives no plan. The health report shows it as `payment-unmatched`; an admin finds the user and sets their plan on the Users page.
- **Only one paid plan at a time.** Buying again while a paid plan runs, even a cancelled one, gets 409. So does buying while the renewal of the last plan is still open, because Razorpay could charge both; the user cancels that plan first. Switching plans: cancel, wait for the period to end, buy the other.
- **Two tabs, one payment.** `billing_checkouts` keeps the subscription each user last started to pay for. Pressing Pay again asks Razorpay about it: one that is still unpaid (`created`) is handed out again for the same plan, or ended first when the user chose another plan; one that is paid while its webhook is still on its way gives 409. Two requests at the same moment get the same subscription.
- **Disabled users.** `SubscriptionExpiry` also stops, every hour, the renewal of users an admin disabled (`CancelAtPeriodEndAsync`, or ended at once while `past_due`). No refund: a user who is enabled again has the plan until the paid period ends. If Razorpay cannot be reached the user is disabled all the same, and it is tried again in an hour.
- **Cancelling** asks Razorpay to stop at the end of the cycle and sets `cancel_at_period_end`. A plan whose renewal failed (`past_due`) is ended at Razorpay at once; if its paid period is over, the user is on Free straight away and can buy again. No refund; see the refund policy.
- **Ending a plan.** `SubscriptionExpiry` (run hourly by `BillingExpiryWorker`, needs `Workers:Enabled`) sets `expired` and returns the user to Free when a cancelled plan's period is over, or an active one is 2 days past its end with no renewal. An unpaid one is first looked up at Razorpay: if it was renewed and only the webhook was lost, the period is moved on and the plan stays (the payment itself is missing from our list, and a warning is logged). Otherwise it is ended there, so it cannot be charged later. If Razorpay cannot be reached, it is tried again every hour, for up to 7 days after the period's end. Alert times beyond the plan are switched off by `PlanChanger`, which the admin screen, the webhook and this job all use.
- **Audit.** `billing.activate`, `billing.expire` and `billing.cancel` rows are written like admin changes, with no actor for the first two, nor for the cancellation of a disabled user's plan.
- **Receipts.** The webhook only stores the payment; `ReceiptWorker` emails the receipt within a minute (see workers.md, W5). Razorpay may send its own too.
- **Not built:** a rate limit on `subscribe`, moving between paid plans in one step, and refunds.

## Dashboard and profile

Code is in `JobAlert.Api/Profile/`. The app makes one call to open, and one for each change.

- **One call.** `GET /api/dashboard` returns the user, the saved answers, the list of roles, the matching jobs, the other open jobs (`otherJobs`; each job has `companyWebsite`, used only for its logo), the recent alerts, `alertSlots` (the alert times switched on, earliest first), the billing state (plans that can be bought monthly and yearly, `yearlyPriceMonths`, the running paid plan with its `period`, and `plans`: every active plan with its price and limits, read in the same statement as the user), `limits` (how much the profile forms accept, from `app_limits`, also read in the same statement), and `onDemandPending` (true while the user's on-demand request waits to be prepared or its email waits to be sent, also read in the same statement). Signing in returns the same, so it needs no second call.
- **At most seven queries,** however much data there is: one for the session and six in `DashboardReader`. A test counts them. With 60,000 jobs in the last 30 days the answer takes about 0.8 seconds, and a later page of `GET /api/jobs` at most 2.
- **Which jobs.** (City names, states and excluded words: `PlaceNames` and `ExcludedWords`, shared with the prepare worker.) Active, from a company that is not switched off, first seen in the last 30 days, and matching the user's roles, company types (a company of the type Other fits everyone), work modes and cities. A remote job does not need the city, but must be open to the user's country (`jobs.remote_countries`, the same rule as the emails). The newest 100 are sent, and `hasMoreJobs` tells whether there are more. Saved and applied jobs are always included, up to 200.
- **Work mode not said.** Most jobs do not say how one works. They are stored as `unknown` and count for users who chose Hybrid or Onsite (`WorkModeClassifier.ModesFor`, shared with the prepare worker).
- **Other open jobs.** `otherJobs` are the jobs of the last 30 days that do not match, those with one of the user's roles first, then the newest. The app shows them as "Beyond your search"; they are never emailed. The first 100 come with the dashboard, and `GET /api/jobs` gives the next pages of both lists.
- **Same rules as the emails.** The prepare worker must match jobs in the same way. Change both together.
- **Profile limits.** The number of top skills (fewest and most), preferred cities and dream companies is set by the admins (`GET` and `PUT /api/admin/limits`, table `app_limits`; defaults 3, 6, 2 and 20 in `ProfileLimits.Defaults`). `ProfileWriter` checks them on every save of preferences or skills and answers 400 with the number in the message; `SaveDetailsRequest` only keeps the widest lists the API accepts at all (`ProfileLimits.Ceilings`: 30 skills, 10 cities, 100 dream companies). A lowered limit does not touch answers already saved: a user meets it when they next save that part.
- **Saving.** `PUT /api/me/details` takes any of the four parts and leaves the others as they are. Saving `alertSlots` is the last onboarding step: it creates the `notification_schedule` rows (07:30, 13:30, 18:30), limited by the plan, and sets `onboarding_completed`. After onboarding the Alerts tab saves `alertSlots` again to change the times: rows are switched on or off, and a time switched off while it waits to be prepared (`pending`) goes back to `idle`, so it does not send. A plan with one alert a day always has the morning.
- **Checks.** The API checks the same as the forms (`SaveDetailsRequest`), because anyone can call it: a phone number of at most 15 digits with the country code, a LinkedIn address or profile name and no other link, experience up to 50 years, and at least 2 company types. `ProfileWriter` also drops skills, companies and cities that are there twice ("React" and "react"), and the cities of someone who wants remote jobs only.
- **Phone numbers** are encrypted with AES-256-GCM, tied to the user's id. A number that cannot be read is logged and returned as null, so the user enters it again.
- **Deleting the account** first ends, at Razorpay and at once (`IPaymentProvider.CancelNowAsync`, `cancel_at_cycle_end = 0`), every subscription of the user that is `active` or `past_due`, or that expired here without being ended there, so a deleted user is never charged again; nothing is refunded. Each ended one is saved as `cancelled` at once, so a retry skips it. If Razorpay refuses, the API asks it for the subscription's status (`IPaymentProvider.GetSubscriptionAsync`): one that is already `cancelled`, `completed` or `expired` there is over (our row is stale because a webhook was lost or late), so it is marked `cancelled` and the deletion goes on. If the status is anything else, or cannot be read, nothing is deleted and the API answers 502 with the reason. Then it deletes the `users` row; the other tables follow by cascade, payments included. In the same transaction it empties the before and after snapshots of the user's `audit_log` rows, and the email and webhook body of unmatched payments made with the user's email, so no name or email stays.

## Confirmation codes (OTP)

A code emailed to the person who is signed in, asked for before a risky action. Code: `JobAlert.Api/Otp/OtpService.cs` (the logic), `Controllers/OtpController.cs` (three calls), `JobAlert.Core/Entities/OtpChallenge.cs` (the entity and the list of purposes), table `otp_challenges` ([schema.md](schema.md#26-otp_challenges)), app side in [frontend.md](frontend.md#confirmation-code-dialog).

**Words.** A *purpose* is one protected thing, for example "disable a user". Its *flag* is "unlocked": true while a code of that purpose was verified less than `Otp:FlagMinutes` (15) ago. Each purpose has its own flag, so a code for `user_disable` never unlocks `admin_remove`. There is no stored flag: it is read from `otp_challenges.verified_at`, so nothing can be left on by mistake and it ends by itself.

### Flow

```mermaid
sequenceDiagram
    actor A as Admin
    participant FE as App (OtpDialog)
    participant API as OtpController, OtpService
    participant DB as otp_challenges
    participant Mail as Email
    A->>FE: Disable user
    FE->>API: GET /api/otp/status?purpose=user_disable
    API-->>FE: verified false
    FE->>API: POST /api/otp/send { purpose }
    API->>DB: end the waiting code, insert the new one (HMAC of the code)
    API->>Mail: the code, to the admin's own address
    API-->>FE: { challengeId, email }
    A->>FE: types the code from the email
    FE->>API: POST /api/otp/verify { challengeId, code }
    API->>DB: one UPDATE counts the try, then compare
    API-->>FE: { verified: true }, and verified_at is set
    FE->>API: PUT /api/admin/users/{id} { isActive: false }
    API->>DB: UserAdmin asks OtpService: unlocked? yes
    API-->>FE: the user, now disabled
```

### Where each thing lives (the central places)

| What | Where | Notes |
|---|---|---|
| The list of purposes (the flags) | `OtpPurposes` in `JobAlert.Core/Entities/OtpChallenge.cs`: a constant per purpose, `All`, and `NeedsAdmin(purpose)` | The one list. The API, the database rule and the tests read it |
| The database rule | CHECK `ck_otp_challenges_purpose`, built from `OtpPurposes.All` in `BillingAndAuditConfigurations.cs` | A new purpose needs a migration that replaces the CHECK |
| The limits and times | `Otp` section of `appsettings.json` (`OtpOptions`) | Not per purpose: all purposes share them |
| Where a purpose is required | In the code that does the action, through `OtpService.RequireAsync<T>(userId, purpose, ct)`. Today `UserAdmin.UpdateAsync` | The server decides. The app only shows the dialog |
| The same list in the app | `OTP` in `frontend/src/api/otp.ts` | Keep equal to `OtpPurposes` |
| Where the app asks | `useOtpGate().require(OTP.x, 'title')`. Today `AdminUsersTab` (Make admin, Remove admin, Disable user) and `AdminUsersDownload` (Download all users) | |
| The purposes today | `admin_grant`: making a user an admin. `admin_remove`: taking admin access from an admin. `user_disable`: disabling an active user. `users_export`: downloading every user's data (`UserExport`, asked in `AdminUsersDownload`) | All need an admin. Each is its own flag |

### Adding a purpose

1. **Name it.** In `OtpPurposes` add `public const string MyThing = "my_thing";` (at most 30 characters, snake_case), add it to `All`, and to `NeedsAdmin` if only admins may ask for it.
2. **Allow it in the database.** `dotnet ef migrations add AllowMyThingOtp ...` from `backend/`. The generated migration changes `ck_otp_challenges_purpose`; check that its `Down` puts the old rule back, and delete rows of the new purpose first if the old rule would reject them. Never edit `OtpChallenges`.
3. **Require it on the server**, where the action happens, before changing anything: `if (await otp.RequireAsync<MyResult>(actorId, OtpPurposes.MyThing, ct) is { } locked) return locked;` It answers 403 with `code: "otp_required"`. Do it after the other checks that refuse the request for good (so nobody types a code for a request that will fail) and before the first write.
4. **Ask in the app.** Add the purpose to `OTP` in `src/api/otp.ts`, and in the handler of the button: `if (!(await otp.require(OTP.myThing, 'Do my thing'))) return;` with `const otp = useOtpGate()` and `{otp.dialog}` rendered once in the component.
5. **Tests.** In API tests, unlock with `ApiFactory.UnlockAsync(account, OtpPurposes.MyThing)` for tests of the action itself, and add a test that the action answers 403 `otp_required` without it and that another purpose's code does not open it. In frontend tests the fake admin API (`src/test/apiAdmin.ts`) keeps `state.otp.unlocked`.
6. **Docs.** Add the purpose to the table above, and to the endpoint row of the action.

Purposes need no new controller, endpoint or table. `OtpController` takes the purpose as data.

### Rules

- **Sent to the signed-in user's own address** only, never to an address in the request. The email says what to do if the user did not ask (somebody else is using the session).
- **Limits.** A code lives `LifetimeMinutes` (10) and has `MaxTries` (5) wrong tries. A new code for the same purpose ends the one waiting. At most one code per `PauseSeconds` (60) and `MaxPerHour` (5) for one user and purpose (429 with the reason); the counts come from the table, so they hold with several servers and after a restart. `OtpPerMinute` (10) limits the calls on top of that. A code that could not be emailed is deleted at once and does not count.
- **Tries cannot be raced.** `verify` first counts the try with one `UPDATE ... WHERE` on a row of that user that is open and has tries left, then compares the code in constant time (`CryptographicOperations.FixedTimeEquals`). A right code is accepted on its last try too.
- **Hashed with a secret.** `code_hash` is HMAC-SHA256 with a key derived from `Jwt:Key`, over the challenge id and the code. Changing `Jwt:Key` makes waiting codes unusable (they last 10 minutes) and does not lock anyone out.
- **The code is never logged, audited, or in an answer.** Only the masked address is returned. The action that was unlocked keeps its normal audit row (`user.disable`, `user.admin-revoke`); sending and verifying write none.
- **One user's challenge is not another's.** `verify` looks the row up by id and `user_id`; another user's id answers 404.
- **Order of checks in `UserAdmin.UpdateAsync`:** nothing to change, self lock-out, `Admin__Emails`, then the code, so an admin is not asked for a code for a change that is refused anyway. The app asks before it calls, so it may ask once for a change the API then refuses (for example removing an address that is in `Admin__Emails`).
- **Cleanup.** `DataCleanup` deletes codes that expired `Cleanup:OtpHours` (24) ago and are not unlocking any more. Expiry is always checked by the queries, so cleanup is housekeeping only. See [workers.md](workers.md#w6-data-cleanup).
- **Not covered.** The existing code for viewing the job API keys (`KeyCodes`, `ApiKeyAccess`) is separate: in memory, one purpose. It can move to this service later by adding a purpose.

## Planned abstractions (not created yet)

| Name | Project | Purpose |
|------|---------|---------|
| `IJobSource` | Core | **Done.** `GetJobsAsync(company)` returns the jobs or a failure kind. `JobBoards` in Infrastructure/Jobs/Boards picks the board by `companies.ats_type`; faked in tests |
| `IJobBoard` | Core | **Done.** One kind of board: `GreenhouseJobSource`, `LeverBoard`, `AshbyBoard`, `SmartRecruitersBoard`, `WorkdayBoard`. To add one: a new class, its code in `JobApi.Boards`, a link in `BoardLink`, and a migration for the two CHECKs and the `job_apis` row |
| `IJobSearchApi` | Core | **Done.** `SearchAsync(search, keys)` returns jobs with their company name, or a failure kind. `AdzunaApi`, `GoogleJobsApi`, `JSearchApi`, `BrightDataApi` in Infrastructure/Jobs/Search. To add one: a new class, its code and first values in `JobApi`, a row in `job_apis` by migration |
| `IEmailTemplateRenderer` | Core | **Done.** Renders html and text bodies by plan. Implementation `EmailTemplateRenderer` in Workers/Send, templates embedded from `Send/Templates/*.html` |
| `IEmailSender` | Core | **Done.** `SmtpEmailSender` (MailKit, Brevo SMTP relay) in Infrastructure/Email; a fake in tests. Returns Accepted, Transient or Permanent |

## Endpoints

| Route | Status |
|-------|--------|
| `GET /health`, `GET /api/health` | Done, returns `{ "status": "healthy" }`. `/health` only says the process runs; from outside, nginx answers `/health` with `/api/health`. `/api/health` also checks the database and answers 503 `database unreachable` when it cannot be reached. It needs no session and is not rate limited, so it never opens a connection per request: `DatabaseHealth` (`Monitoring/`) keeps the answer for 5 seconds, calls that arrive together share one check, and a check that takes more than 3 seconds counts as down |
| `POST /api/auth/google` | Done. Body `{ "credential": "<Google ID token>" }`. Sets the session cookie and returns the dashboard. 401 invalid token, 403 disabled user, 409 email in use, 503 Google not set up or not reachable |
| `POST /api/auth/logout` | Done. Clears the cookie, 204 |
| `GET /api/dashboard` | Done. Everything the app shows; see [Dashboard and profile](#dashboard-and-profile). 401 without a session |
| `GET /api/jobs?matches=false&skip=100` | Done. The next 100 jobs of one list, `{ jobs, hasMore }`: the matching ones (`matches=true`) or the other open ones. `skip` is how many are loaded already. Empty before onboarding is finished |
| `POST /api/billing/subscribe` | Done. Body `{ "plan": "pro", "period": "yearly" }` (`period` is `monthly` when left out; 400 for another value or a plan with no yearly id). Creates a monthly or yearly Razorpay subscription for the signed-in user, or takes the unpaid one started before, and returns `{ keyId, subscriptionId }` for the checkout. Nothing is charged yet. 400 plan cannot be bought, 409 a paid plan already runs or the last payment is still being confirmed, 502 Razorpay failed, 503 payments not set up |
| `POST /api/billing/cancel` | Done. Stops renewal at the end of the paid period. Returns the dashboard. 404 nothing to cancel, 502 Razorpay failed |
| `POST /api/billing/razorpay/webhook` | Done, anonymous, proved by the signature. Gives or ends plans; see [Billing](#billing). 400 bad signature, 413 body over 256 KB, 503 not set up, otherwise 200 |
| `PUT /api/me/details` | Done. Body with any of `profile`, `preferences`, `skills`, `alertSlots`. Returns the new dashboard, because other preferences match other jobs. 400 if something is not valid |
| `PUT /api/me/alerts` | Done. Body `{ "enabled" }`. Pauses or resumes all alerts, 204. Resuming also undoes an unsubscribe from an email link. The dashboard shows alerts as off while the user is unsubscribed, and says why (`unsubscribed`) |
| `POST /api/me/alerts/now` | Done (`OnDemandAlerts`). Asks for an email with the new matching jobs now: sets the user's `on_demand` schedule row to pending, due at once, and W2 and W3 handle it like a slot, usually within two minutes. 200 `{ message }`. 403 when the plan has no `allows_on_demand` (only Premium has); 409 with the reason before onboarding is finished, while alerts are paused or unsubscribed, while one is already pending or being prepared, or when today's on-demand email (the user's day) exists, unless it failed. Asking when there is no new job still sends an email, one that says there is none (`Prepare:SendWhenNoJobs`), and that uses up the day; with the option off it sends nothing and does not use up the day |
| `POST /api/unsubscribe?token=` | Done, no session needed. Sets `users.unsubscribed_at`; again changes nothing. The token is the user id signed with a key derived from `Jwt:Key`, from the link in the email; it never expires. Mail apps post here for the `List-Unsubscribe-Post` one-click header (form body, urlencoded or multipart, ignored); the `/unsubscribe` page posts after a click. 204, or 400 for a token that is not ours. A GET changes nothing, because mail scanners open links |
| `POST /api/unsubscribe/reason?token=` | Done, no session needed. Body `{ reason, note }`, both optional: one of `LeaveReasons.All` and up to 500 characters. Kept only for a user who is unsubscribed; 204. 400 for a bad token, an unknown reason or a long note |
| `POST /api/unsubscribe/undo?token=` | Done, no session needed. Turns the alerts back on (clears `unsubscribed_at` and the reason, sets `alerts_enabled`), 204 |
| `PUT /api/me/jobs/{id}` | Done. Body `{ "saved", "applied" }`, 204. 404 if the job is gone. Safe to call from several places at once |
| `DELETE /api/me` | Done. Ends a paid plan at Razorpay, then deletes the account and signs out, 204. 502 with the reason, and nothing deleted, when Razorpay cannot end the plan. 409 for the only active admin, who must make someone else an admin first |
| `GET /api/me` | Done. Not used by the app, which gets this with the dashboard. One query: id, email, name, photo, plan, role and `onboardingCompleted`. 401 without a session |
| `GET /api/admin/settings` | Done, admins only. The running app settings, with secrets masked. Connection string, `Jwt` and environment variables are left out. Read-only; editing comes later |
| `GET /api/admin/companies`, `GET /api/admin/companies/{id}` | Done, admins only. List: query `search` (name or slug), `typeId`, `active`, `failing`, `fromApi` (true: only those a job search API added), `page`, `pageSize` (max 100). Answer `{ items, total }`; a row has the type name, open jobs, last fetch status and error, `consecutiveFailures` and `isFailing` (active and at `Fetch:FailureFlagThreshold` or more). Three queries however long the list |
| `POST /api/admin/companies`, `PUT /api/admin/companies/{id}` | Done. Body `{ name, atsType, slug, host, site, companyTypeId, website, isActive }`. Name unique without regard to case. `atsType` is `greenhouse` (when left out on add), `lever`, `ashby`, `smartrecruiters` or `workday`; the slug follows the rules of that board, and Workday needs `host` and `site` too (the slug is the tenant). The board must be unique; website http(s) or empty. 400 invalid, 404, 409 duplicate (also when two admins add the same at once). `isActive` left out: true on add, unchanged on edit. A company from a job search API (`isFromApi`) has no board, and its slug in the body is ignored until the body has a board type. Another board type clears the failures |
| `POST /api/admin/companies/{id}/reset-failures` | Done. Sets `consecutive_failures` to 0 after the cause was fixed |
| `DELETE /api/admin/companies/{id}?confirm=true` | Done. Deletes the company and, by cascade, its jobs, matches and users' saved links. 400 without `confirm=true`, saying how many jobs would go. Deactivating (`isActive` false) is the normal way to stop fetching |
| `GET /api/admin/company-types`, `POST /api/admin/companies/check-slug` | Done. The types for the form (including GCC and Other). The check takes `{ atsType, slug, host, site }`, asks that service whether the board exists and how many jobs it has, and saves nothing |
| `GET /api/admin/roles`, `GET /api/admin/roles/{id}` | Done, admins only. All roles by `sortOrder`: keywords, `isActive`, `followers` (users who follow it) and `matchedLast24h` (jobs first seen in the last 24 h that match). Three queries however many roles |
| `POST /api/admin/roles`, `PUT /api/admin/roles/{id}` | Done. Body `{ name, titleKeywords, isActive, sortOrder }`. Name unique without regard to case, spaces collapsed; the slug is made from the name on add and never changes. Keywords are trimmed, lower case, without repeats: 1 to 50, up to 100 characters each. Answer `{ role, backfill }`: when the keywords or the active switch changed (always on add), the matches of recent jobs are rebuilt in the same transaction and `backfill` says how many were `removed` and `added`, otherwise it is null. 400 invalid, 404, 409 duplicate name |
| `POST /api/admin/roles/{id}/backfill` | Done. Rebuilds the matches of recent jobs without changing the role. Same answer |
| `DELETE /api/admin/roles/{id}` | Done. 409 while any user follows the role (the message gives the number); deactivate it instead. Otherwise deletes it and its `job_roles` rows |
| `GET /api/admin/health?days=7` | Done, admins only. `days` 1 to 90 sets the period of the email counts. Users (active, onboarding, unsubscribed, disabled, admins) and by plan, companies (active, inactive, failing), the last 10 fetch runs, `notification_schedule` rows by status, emails by status in the period, sent in the last 24 h against `Send:DailyLimit`, the age of the oldest `ready` email, `workersEnabled`, `emailConfigured`, the last 5 admin changes, and `attention`: a list of `{ kind, severity, message, entityType, entityId }`. Kinds: `workers-disabled`, `email-not-configured`, `no-active-companies` (no board and no usable API), `job-api-failing`, `job-api-no-key`, `company-failing`, `fetch-run-failed`, `fetch-run-stuck`, `schedule-stuck`, `emails-stuck`, `schedule-failed`, `emails-failed`, `daily-limit`. A fixed number of queries |
| `GET /api/admin/users`, `GET /api/admin/users/{id}` | Done, admins only. List: query `search` (name or email), `plan`, `status` (`active`, `onboarding`, `unsubscribed`, `disabled`), `failedEmail`, `admin`, `page`, `pageSize`; newest first. A row has the plan, status, admin flag, `usesGoogle` (false only for an account from the time of passwords), primary role and failed emails of the last 7 days. Three queries however long the list. Details add the city, roles (primary first), company types, work modes, locations, skills, experience, alert times, the last 10 emails and saved jobs. The phone number is never sent |
| `GET /api/admin/users/export?columns=mobile,plan` | Done, admins only, needs the code for `users_export` (else 403 `otp_required`). Every user as an Excel file (`XlsxWriter`, every cell text, so nothing is read as a formula). Name and email are always in; `columns` adds groups from `UserExport.Groups`: `mobile`, `plan`, `dates`, `preferences`, `alerts`, `unsubscribe`, `feedback`. Adds a `users.export` audit row with the columns and the number of rows, never the data. 400 for an unknown group |
| `PUT /api/admin/users/{id}` | Done. Body with any of `plan`, `isAdmin`, `isActive`. A smaller plan switches off the later alert times (a pending one goes back to idle); a bigger one switches nothing on. Disabling signs the user out at their next request, and the billing worker stops their paid plan from renewing within an hour. 400 nothing to change, an unknown plan, or an admin locking themselves out; 404; 409 taking admin access from an address in `Admin__Emails`, which would get it back at the next sign-in. **403 with `code: "otp_required"`** when making a user an admin (`isAdmin: true`, user not an admin yet) without an unlocked `admin_grant`, taking admin access from an admin (`isAdmin: false`) without `admin_remove`, or disabling an active user (`isActive: false`) without `user_disable`; see [Confirmation codes](#confirmation-codes-otp). Setting what is already so, enabling and plan changes need no code |
| `POST /api/otp/send` | Done, needs a session, rate limited (`OtpPerMinute`). Body `{ purpose }` (`admin_grant`, `admin_remove`, `user_disable` or `users_export`). Emails a 6 digit code to the signed-in user's own address and answers `{ challengeId, email (middle hidden), expiresInSeconds }`; the code is never in the answer. A new code ends the one waiting. 400 unknown purpose, 403 the purpose is for admins and the user is not one, 429 less than a minute since the last code of that purpose or 5 in an hour, 503 the email could not be sent (nothing is kept then) |
| `POST /api/otp/verify` | Done, needs a session, rate limited. Body `{ challengeId, code }`. Answers `200 { verified, attemptsLeft }`: true for the right code, which unlocks the purpose; false for a wrong one, which costs a try (5 a code). 400 when the code is not 6 digits (no try is spent), 404 for an id that is not the caller's or does not exist, 410 for a code that expired, was used or has no tries left |
| `GET /api/otp/status?purpose=` | Done, needs a session, rate limited. `{ verified, validUntil }`: true while a code of that purpose was verified less than `Otp:FlagMinutes` (15) ago. Lets the app skip the dialog. 400 unknown purpose |
| `GET /api/admin/activity` | Done, admins only. The audit log, newest first: query `entityType` (`company`, `role`, `user`, `job_api`), `page`, `pageSize`. Each entry has the actor, the action, the name of what changed at that time (`entityName`) and the `before` and `after` snapshots. Two queries per page |
| `POST /api/webhooks/brevo?key=` | Done, no session; the key must equal `Email:WebhookKey`. Brevo's event JSON (one object or a list). Hard bounce, invalid email and blocked set the `sent` email to `bounced`, and the first two also pause the user's alerts; spam sets it to `complained` and unsubscribes the user; `unsubscribed` unsubscribes. Other events are ignored. 204, 401 wrong key, 404 when no key is set. See [workers.md](workers.md#w3-send-worker) for the Brevo setup |
| `GET /api/admin/insights?days=14` | Done, admins only. `days` 1 to 30 (default 14), counted in `Fetch:TimeZone`. Every day of the period with emails sent by slot (morning, afternoon, evening) and on demand (`sentOnDemand`), new and matched jobs and captured revenue in paise; email totals (sent, failed, bounced, complained, average seconds from prepared to sent); the newest fetch run of each slot and day; the top 5 roles by matched new jobs and companies by open jobs; sign-ups and how many finished onboarding, and per day `signedUp`; and `revenue` (`revenuePaise`, `payments`, `toReview`, `paidUsers` now). Eight queries however much data there is; rows are grouped by day in memory |
| `GET /api/admin/limits`, `PUT /api/admin/limits` | Done, admins only. The profile limits: `{ limits, defaults, min, max }`, each with `skillsMin`, `skillsMax`, `locationsMax` and `dreamCompaniesMax`. The PUT takes the four values; 400 with the reason when one is outside its range (`min` to `max`) or the fewest skills is more than the most. A change is audited as `limits.update` with the values before and after, and saving the same values again changes and audits nothing |
| `GET /api/admin/job-search`, `PUT /api/admin/job-search` | Done, admins only. The GET answers everything the Settings page shows: `settings`, `defaults`, `ranges`, `runsPerDay` and `apis`. Each API has its switch, `callsPerRun`, `monthlyLimit` (null: none), `callsThisMonth`, the defaults of both numbers, `searchCount` (how long its list of searches is), the last run, and for its keys only `{ isSet, isReadable, ending }`: `ending` is the last 4 characters of a key of 16 or more, otherwise null. The PUT takes `searchTerms`, `countries`, `locations`, `maxAgeDays` (1 to 30), `resultsPerPage` (10 to 50) and `keepDays` (3 to 60); lists are trimmed and doubles removed. 400 with the reason. Audited as `job-search.update` |
| `PUT /api/admin/job-apis/{code}` | Done, admins only. Body with any of `isEnabled`, `callsPerRun` (1 to 100), `monthlyLimit` (1 to 1,000,000, or 0 for none), `apiKey`, `appId` (the zone for Bright Data); what is left out stays, and an empty key removes the saved one. A new key clears the last error. Answers like the GET above. 400, 404 unknown code. Audited as `job-api.update`, where a key is only "set", "not set", "changed" or "removed" |
| `POST /api/admin/job-apis/{code}/test` | Done, admins only, at most 10 a minute. Makes one real search with the saved key and stores nothing: `{ works, search, jobs, matching, error, callsThisMonth }`; `matching` is how many fit a role. It counts for the monthly limit, and is refused once that is reached. 400 without a key, 404 for the job boards |
| `POST /api/admin/job-apis/keys/code` | Done, admins only, at most 10 a minute. Emails a 6-digit code to the signed-in admin's own address and answers `{ email }`. 429 within a minute of the last code or after 5 in an hour, 503 when the email could not be sent |
| `POST /api/admin/job-apis/keys` | Done, admins only, at most 10 a minute. Body `{ code }`. Answers the saved keys, `[{ code, appId, apiKey }]`, with `Cache-Control: no-store`. A code works once, for 10 minutes and 5 tries, and only for the admin it was sent to; otherwise 400 with the reason. Audited as `job-api.view-keys`, without the keys. The codes are kept hashed in memory (`KeyCodes`), so a restart ends them; with several servers both calls must reach the same one |
| `GET /api/admin/payments` | Done, admins only. Every payment Razorpay reported, newest by `paid_at` (or when it was stored): query `status` (`captured`, `review`), `page`, `pageSize`. Each row has the amount in paise, the status, the user's name and email (null for a payment matched to no user, which then shows the payer's email), the plan code of its subscription, and the Razorpay payment and subscription ids. Two queries a page however many payments there are |
| `GET /api/admin/payments/split` | Done, admins only. For each paid plan, monthly and yearly: price, taxable value, CGST, SGST, Razorpay's fee and what is kept, in paise, with `gstCharged`, `feePaise` and `yearlyPriceMonths` |
| `POST /api/admin/fetch-runs` | Done, admins only. Body `{ slot }`. Runs that slot's fetch now, in the background (`ManualFetch`), and plans the slot when it ends. 400 an unknown slot; 409 with the reason before the slot's time today, after it worked today, while a fetch runs, or where the workers are off. Audited as `fetch.run` |
| `POST /api/admin/emails/{id}/resend` | Done, admins only. For a `failed` email: sets the user's schedule row of that slot to `pending`, due now, so the prepare worker builds a fresh email with the released jobs and newer ones. A failed email of today is deleted first (one email per slot and day). 404; 409 with the reason when it is not failed, the user is disabled, unsubscribed or paused, the slot is off for the plan or being prepared, today's email of that slot exists, or an older email would take the place of today's (the slot's time has not come yet, or it is an on-demand email). Audited as `email.resend` on the user |

**Audit.** Every admin change adds an `audit_log` row (`company.create`, `update`, `activate`, `deactivate`, `reset-failures`, `delete`; `role.create`, `update`, `backfill`, `delete`; `user.plan`, `admin-grant`, `admin-revoke`, `disable`, `enable`; `fetch.run`; `email.resend`; `limits.update`; `job-search.update`; `job-api.update`, `view-keys`) with the actor and before and after JSON, in the same save as the change (`AdminAudit`). For roles the after JSON also holds the backfill counts. The activity API reads it, and the health answer shows the last five.

**Role matches.** A role's matches are rebuilt for jobs first seen in the last `Prepare:CutoffHours` (48), because older jobs are never emailed. Older matches stay as they were. A deactivated role loses its recent matches, and gets them back when it is activated again. The SQL is `JobRoleMatcher.RebuildRoleAsync`, the same phrase search the fetch worker uses.

## CI

`.github/workflows/tests.yml` runs on every pull request and on pushes to main and dev. The backend job builds `JobAlert.sln` in Release and runs `dotnet test` for each project matching `backend/tests/*/*.csproj`; the Testcontainers tests need Docker, which GitHub-hosted Linux runners provide. The frontend job runs `npm ci`, `lint`, `test` and `build`. To make the check required, turn on branch protection in the repo settings and require the two jobs.

## Docker

`docker-compose.yml` has three services: `frontend` (nginx on port 80, proxies `/api/` to the backend and looks its address up again every 10 seconds through Docker's DNS, so the backend container can be replaced alone; compresses the answers and adds the security headers described in [frontend.md](frontend.md#security-headers)), `backend` (port 8080, not published) and `db` (Postgres 16, port not published, named volume `pgdata`).

**On the two servers.** UAT (AWS) and production (Hostinger) do not build on the server: GitHub builds the images and sends them over SSH, and `docker-compose.yml` plus `docker-compose.aws.yml` (Caddy for HTTPS, prebuilt images) start them. Setup, credentials, operations and troubleshooting: [deploy-prod.md](deploy-prod.md) and [deploy-aws.md](deploy-aws.md).
