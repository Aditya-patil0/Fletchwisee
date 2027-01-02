# End-to-end flows and diagrams

How data moves through the system, from a user signing in to an email arriving. Diagrams are Mermaid (rendered by GitHub and the VS Code Markdown preview). Behaviour details and SQL are in [workers.md](workers.md); tables are in [schema.md](schema.md).

Legend: **planned** means designed but not coded yet. The schema, migrations, `/health`, recovery statements A to F, job fetching (W1), email sending (W3), sign-in, onboarding and the dashboard exist today.

## 1. System overview

```mermaid
flowchart LR
    User([User browser]) -->|HTTPS| Nginx[nginx frontend<br/>port 80]
    Nginx -->|/api/| Api[JobAlert.Api<br/>ASP.NET Core]
    Api --> DB[(PostgreSQL 16)]
    subgraph Host[Same process when Workers:Enabled=true]
        Api
        W0[W0 Startup recovery]
        W1[W1 Fetch]
        W2[W2 Prepare]
        W3[W3 Send]
    end
    W0 --> DB
    W1 --> DB
    W2 --> DB
    W3 --> DB
    W1 -->|HTTP| GH[Job boards<br/>Greenhouse, Lever, Ashby,<br/>SmartRecruiters, Workday]
    W1 -->|HTTP, with keys| JA[Job search APIs<br/>Adzuna, Google Jobs, JSearch, Bright Data]
    W3 -->|API| Mail[Email provider<br/>SES or Resend]
    Mail -->|bounce / complaint webhook| Api
    Google[Google sign-in] --> Api
```

Workers never call each other. They only read and write tables, so each can crash and restart on its own.

## 2. Startup sequence

```mermaid
sequenceDiagram
    participant Host as .NET host
    participant W0 as W0 StartupRecovery
    participant DB as PostgreSQL
    participant W as W1, W2, W3
    Host->>W0: StartAsync (awaited first)
    W0->>DB: Database.MigrateAsync()
    W0->>DB: BEGIN
    W0->>DB: A stuck schedule rows (attempts left) to pending
    W0->>DB: B stuck schedule rows (attempts used) to failed
    W0->>DB: C stale pending rows to idle
    W0->>DB: F orphan fetch runs to failed
    W0->>DB: D, E stuck and stale emails
    W0->>DB: COMMIT
    W0-->>Host: log one summary line
    Host->>W: start workers in registration order
    Note over Host,W0: If W0 throws, the app does not start
```

Registration order: recovery, fetch, prepare, send. Workers are registered only when `Workers:Enabled` is true; without it neither migrations nor recovery run.

## 3. The full pipeline (one slot, one user)

```mermaid
flowchart TD
    GH[Job boards] -->|jobs per company| W1[W1 Fetch<br/>3 slot times a day]
    JA[Adzuna, Google Jobs, JSearch, Bright Data] -->|jobs per search,<br/>kept when a role matches| W1
    Set[(job_apis, job_search_settings<br/>changed by admins)] --> W1
    W1 -->|upsert| Jobs[(jobs)]
    W1 -->|role keyword match, once per job| JR[(job_roles)]
    W1 -->|log| FR[(fetch_runs)]
    W1 -->|status per company| Co[(companies)]
    W1 -->|step 9: plan the slot| NS[(notification_schedule<br/>QUEUE 1<br/>idle to pending)]
    NS -->|claim, every 1 min| W2[W2 Prepare]
    JR --> W2
    Jobs --> W2
    UP[(user_roles, user_company_types,<br/>user_preferences)] --> W2
    W2 -->|one transaction| ED[(email_deliveries<br/>QUEUE 2, status ready)]
    W2 -->|one transaction| UJD[(user_job_deliveries)]
    W2 -->|schedule row back to idle| NS
    ED -->|claim, SKIP LOCKED, every 150 s| W3[W3 Send]
    UJD --> W3
    W3 -->|render by plan_code| Mail[Email provider]
    Mail -->|accepted| Sent[status sent]
    W3 -->|transient error| Retry[status ready,<br/>later next_attempt_at]
    W3 -->|permanent error or 5 attempts| Fail[status failed,<br/>jobs released]
```

## 4. W1 Fetch worker flow

```mermaid
flowchart TD
    T[PeriodicTimer, every 1 min] --> Due{Slot due, no completed or<br/>running run today,<br/>and not later than MaxLatenessHours?}
    Due -->|no| T
    Due -->|yes| Lock{pg_try_advisory_lock<br/>on one open connection}
    Lock -->|not free| T
    Lock -->|got it| S1[1. insert fetch_runs running]
    S1 --> S2[2. load active companies]
    S2 --> S3[3. fetch each company<br/>5 parallel, 150 ms spacing,<br/>20 s timeout, 3 retries on 429 and 5xx]
    S3 --> Ok{Company ok?}
    Ok -->|yes| S4[4 and 7. upsert jobs, ON CONFLICT DO UPDATE last_seen_at,<br/>and insert job_roles for new and retitled ones, in one transaction]
    S4 --> S5[5. mark vanished jobs inactive]
    S5 --> S6a[6. last_fetch_status=ok,<br/>consecutive_failures=0]
    Ok -->|no| S6b[6. store last_error,<br/>consecutive_failures + 1,<br/>at 5 flag for admin]
    S6a --> More{More companies?}
    S6b --> More
    More -->|yes| S3
    More -->|no| Api[ask the job search APIs that are on and have a key:<br/>the next searches of the list, up to the number per run<br/>and the monthly limit, keep jobs that match a role,<br/>add new companies, and the job boards their links show]
    Api --> S8[8. close the run]
    S8 --> Res{Run status}
    Res -->|success or partial| S9[9. plan the slot:<br/>schedule rows idle or failed to pending]
    Res -->|failed: every company and API failed| Alert[do not plan, email the admins]
    S9 --> Unlock[release the advisory lock]
    Alert --> Unlock
    Unlock --> T
```

Notes:
- A new company's back catalogue is stored with `first_seen_at` set to each job's own posted date when it is older than 24 hours, so only recent jobs count as new and the first runs do not create a flood.
- The vanished-jobs update (step 5) runs only for companies whose fetch succeeded, so an outage never deactivates real jobs.
- `next_run_at = GREATEST(now(), (today + local_time) AT TIME ZONE users.timezone)`: a fetch that finishes after the user's chosen time sends straight away instead of skipping the slot.
- Catch-up: the timer checks "is a slot due and not yet run today", so a restart at 06:20 still runs the 06:00 fetch.

- The job search APIs come after the boards, in the same run. How they take turns, what is stored and what happens on errors is in [workers.md](workers.md#job-search-apis).

Slots, running W1 by hand and the local Podman recipe are in [workers.md](workers.md#how-w1-runs-in-short).

## 5. W2 Prepare worker flow

```mermaid
flowchart TD
    T[Every 1 min] --> Claim[claim up to 50 schedule rows<br/>pending and next_run_at due<br/>status to processing, attempts + 1]
    Claim --> Any{Rows claimed?}
    Any -->|no| T
    Any -->|yes| Recent[load the active jobs of the last 48 h<br/>that match a role, once per run]
    Recent --> Users[load the active users with alerts on:<br/>plan, roles, company types, filters,<br/>jobs already delivered]
    Users --> Match[match in memory: not delivered yet,<br/>filters, plan limit, total count]
    Match --> Save[one transaction:<br/>insert email_deliveries ready and user_job_deliveries<br/>for users with matches, all schedule rows idle]
    Save --> Claim
    Save -.->|error, nothing saved| Single[try each row on its own]
    Single -->|ok| Claim
    Single -->|row fails| Err{attempts < 3?}
    Err -->|yes| Back[pending, next_run_at = now + 1, 5 or 15 min]
    Err -->|no| Failed[schedule row failed]
    Back --> Claim
    Failed --> Claim
```

Notes:
- No matching jobs, an inactive user, or an email that already exists for that slot and day: no email, and the row goes to `idle`.
- The matching rules are listed in [workers.md](workers.md#w2-prepare-worker).

## 6. W3 Send worker flow

```mermaid
flowchart TD
    T[Every 150 s] --> Quota[daily cap: 300 minus sent in the last 24 h] --> Claim[claim up to min of 20 and the quota<br/>ready and next_attempt_at due<br/>status to sending, attempts + 1]
    Claim --> Load[load delivery, jobs by position, user]
    Load --> Pre{User unsubscribed, paused or inactive,<br/>or email older than 3 h?}
    Pre -->|yes| FailRel[status failed with reason,<br/>release jobs]
    Pre -->|no| Render[render template by plan_code,<br/>build Message-ID from the delivery identity]
    Render --> Send[IEmailSender.SendAsync<br/>Brevo SMTP via MailKit]
    Send --> R{Result}
    R -->|accepted| Sent[status sent<br/>provider_message_id, sent_at]
    R -->|transient: connection, timeout, login, 4xx| Tr{attempts < 5?}
    Tr -->|yes| Ready[status ready,<br/>next_attempt_at = now + 1, 5, 15, 30 or 60 min,<br/>error saved]
    Tr -->|no| FailRel2[status failed, release jobs,<br/>shown on the admin health page]
    R -->|permanent: invalid address| FailRel2
    Sent --> More{full batch, and not<br/>only passing errors?}
    More -->|yes| Quota
    Sent -.->|Brevo webhook| BC[bounced or complained]
```

"Release jobs" means deleting that delivery's `user_job_deliveries` rows, so the same jobs can be picked up by the next slot.

## 7. State machines

```mermaid
stateDiagram-v2
    direction LR
    [*] --> idle
    idle --> pending: W1 plans slot or API saves a new time
    failed --> pending: next W1 plan
    pending --> processing: W2 claims
    processing --> idle: email created, no jobs, or user inactive
    processing --> pending: W2 error, retry with backoff
    processing --> failed: 3 attempts used
    pending --> idle: recovery C, overdue more than 3 h
```

`notification_schedule.status`. The CHECK also allows `sent` and `skipped`, which the flow does not use.

```mermaid
stateDiagram-v2
    direction LR
    [*] --> ready: W2 inserts
    ready --> sending: W3 claims
    sending --> sent: provider accepted
    sending --> ready: transient error, retry later
    sending --> failed: permanent error or 5 attempts
    ready --> failed: recovery E, older than 3 h
    sending --> ready: recovery D, stuck with attempts left
    sending --> failed: recovery D, stuck with attempts used
    sent --> bounced: webhook
    sent --> complained: webhook
```

`email_deliveries.status`.

```mermaid
stateDiagram-v2
    direction LR
    [*] --> running: W1 starts a slot
    running --> success: all sources ok
    running --> partial: a company or API failed
    running --> failed: all failed
    running --> failed: recovery F, running more than 1 h
```

`fetch_runs.status`.

## 8. Crash and recovery map

| Crash point | Left behind | Fixed by |
|-------------|-------------|----------|
| W1 mid-run | `fetch_runs` stuck `running` | Recovery F, then the next minute's check retries the slot |
| W2 after claim, before commit | schedule row `processing` | Recovery A (attempts left) or B (attempts used), at the next start or by W2 itself after 15 minutes. A normal shutdown gives the rows back itself |
| W2 before claim finishes retry | schedule row `pending` for hours | Recovery C: set to `idle`, skipped rather than sent late |
| W3 after claim, before result | delivery `sending` | Recovery D: back to `ready`, or `failed` with jobs released, at the next start or by W3 itself after 15 minutes. A normal shutdown gives the rows back itself |
| Email prepared but never sent for 3 h | delivery `ready` | Recovery E: `failed`, jobs released |
| W3 after provider accepted, before marking `sent` | delivery `sending`, email already delivered | Retry may send a duplicate. Accepted; the idempotency key reduces it |
| Two app instances start together | none | Recovery statements are idempotent; W1 uses the advisory lock; W2 checks the status again when it claims; W3 uses `SKIP LOCKED` |

Recovery A to F are implemented. They run at startup; A, B and D also run before each W2 and W3 run.

## 9. Plan limits

| | free | pro | premium |
|---|------|-----|---------|
| `plans.id` | 1 | 2 | 3 |
| `max_slots_per_day` | 1 | 3 | 3 |
| `max_jobs_per_email` | 3 | all (NULL), at most 40 in one email | all (NULL), at most 40 in one email |
| `allows_on_demand` | no | no | yes |
| Price (INR) | 0 | 399 | 799 |
| Email template | 3 jobs + "N more, upgrade" | full list | full list |

`plan_code` is copied onto each `email_deliveries` row at prepare time, so the template is chosen from the plan in force when the email was prepared.

## 10. User-facing flows (planned)

### Sign-in and onboarding

Built.

```mermaid
sequenceDiagram
    actor U as User
    participant FE as Frontend
    participant API as JobAlert.Api
    participant DB as PostgreSQL
    U->>FE: Sign in with Google
    FE->>API: Google ID token
    API->>API: validate token (Google:ClientId)
    API->>DB: find the user by google_sub (or an old password account by email), or create one (plan free, timezone Asia/Kolkata)
    API-->>FE: session cookie (JWT signed with Jwt:Key) and the dashboard
    loop steps 1 to 3: personal details, preferences, skills
        U->>FE: fills in a step
        FE->>API: PUT /api/me/details with that part
        API->>DB: update users (phone encrypted), user_preferences, user_roles, user_company_types
    end
    U->>FE: chooses the plan (Free only, nothing to save) and finishes
    FE->>API: PUT /api/me/details with the alert slots
    API->>DB: insert notification_schedule rows (status idle, local_time per slot), capped by the plan
    API->>DB: users.onboarding_completed = true
    API-->>FE: dashboard with the matching jobs
```

Until `onboarding_completed` is true, W1's slot plan skips the user.

### Opening and using the dashboard

Built. One call loads everything. Tabs, search and filters work on what is loaded.

```mermaid
sequenceDiagram
    actor U as User
    participant FE as Frontend
    participant API as JobAlert.Api
    participant DB as PostgreSQL
    U->>FE: opens the app
    FE->>API: GET /api/dashboard
    API->>DB: at most 6 queries: session, answers, roles, matching jobs, saved jobs, recent alerts
    API-->>FE: dashboard, or 401 for the sign-in screen
    opt saves a job or marks it as applied
        U->>FE: click, shown at once
        FE->>API: PUT /api/me/jobs/{id}
        API->>DB: insert, update or delete the user_jobs row
    end
    opt edits the profile
        FE->>API: PUT /api/me/details
        API-->>FE: new dashboard, with the jobs for the new preferences
    end
```

### Paying for a plan, a failed payment, a refund

Built. The user pays on a Razorpay payment page; Razorpay's webhook is the only thing that changes a plan. The Upgrade button on the Plan tab (or the end of onboarding) shows "Use the same email to pay" and then opens the page.

```mermaid
sequenceDiagram
    actor U as User
    participant FE as Frontend
    participant RZ as Razorpay payment page
    participant API as JobAlert.Api (webhook)
    participant DB as PostgreSQL
    U->>FE: Upgrade, OK
    FE->>RZ: opens the payment page
    U->>RZ: pays (or the payment fails)
    RZ->>API: webhook payment.captured or payment.failed (signed)
    API->>API: check signature
    API->>DB: claim the event id in webhook_events (a repeat stops here)
    alt captured, payer email = a user, amount = a plan price
        API->>DB: payment captured, 30 day subscription (cancelled, no renewal), users.plan_id, audit, event processed, in one save
    else captured, no match
        API->>DB: payment review, no plan; an admin sets it on the Users page
    else failed
        API->>DB: payment failed with the reason, audit; the plan is not touched
    end
    Note over API,DB: ReceiptWorker emails the receipt, or the failure notice, within a minute
    U->>FE: comes back, or refreshes
    FE->>API: GET /api/dashboard
    API-->>FE: the new plan
```

Events may arrive twice or out of order: a repeat of an event id changes nothing, and a payment only moves up (`failed`, then `captured`, then `partially_refunded`, then `refunded`), so a late `payment.failed` never lowers a captured payment. `refund.*` events are stored in `payment_refunds` and set the payment's status; the plan is not changed by a refund yet. After 30 days `BillingExpiryWorker` returns the user to Free.

### Changing a slot time or pausing alerts

- A new `local_time` for a slot updates its `notification_schedule` row; if a slot is already due today the API may set it `pending` with the new `next_run_at`.
- `users.alerts_enabled = false` is a global pause (built: the switch on the Alerts tab, `PUT /api/me/alerts`): W1 does not plan the user, W2 returns the row to `idle`, and W3 drops an email that was already prepared. A hard bounce sets it too.
- Unsubscribe (built: the link in every email and its `List-Unsubscribe` header, `POST /api/unsubscribe`; and the spam complaint or unsubscribe events of the Brevo webhook) sets `users.unsubscribed_at`: W1 does not plan, W2 and W3 drop the work. Switching alerts back on in the dashboard clears it.

### Confirmation code before a risky admin action

Built. Making a user an admin, removing admin access and disabling a user ask for a code emailed to the admin first; each action is its own flag, unlocked for 15 minutes after a right code. The sequence, the limits and how to protect another action with the same service (a new purpose, no new endpoint) are in [backend-architecture.md](backend-architecture.md#confirmation-codes-otp); the dialog is in [frontend.md](frontend.md#confirmation-code-dialog).

### Admin: companies and roles

Built: the admin pages for companies and roles use `/api/admin/companies` and `/api/admin/roles`, and every change is audited; see [frontend.md](frontend.md#admin-dashboard).

```mermaid
flowchart LR
    Admin([Admin]) -->|add or edit company| C[(companies)]
    Admin -->|edit role keywords| R[(roles.title_keywords)]
    R -->|backfill jobs from the last 48 h| JR[(job_roles)]
    C --> A[(audit_log: before and after)]
    R --> A
```

Editing a role's keywords must rebuild `job_roles` for jobs first seen in the last 48 hours, otherwise matches go stale. Every admin change writes `audit_log`. A company with `consecutive_failures >= 5` is flagged for admin review.

### Bounce, complaint and unsubscribe webhook

Built: `POST /api/webhooks/brevo?key=…`, see [workers.md](workers.md#w3-send-worker).

```mermaid
sequenceDiagram
    participant Mail as Email provider
    participant API as JobAlert.Api
    participant DB as PostgreSQL
    Mail->>API: bounce or complaint event (provider_message_id)
    API->>DB: email_deliveries.status = bounced or complained (lookup by provider_message_id)
    opt address does not exist
        API->>DB: users.alerts_enabled = false
    end
    opt complaint
        API->>DB: users.unsubscribed_at = now()
    end
```

## 11. Where each step lives in the code

| Flow | Code location | State |
|------|---------------|-------|
| Startup, recovery A to C | `JobAlert.Workers/Recovery/StartupRecoveryService.cs` | done |
| Recovery D and E | same file | done |
| Recovery F (orphan fetch runs) | same file | done |
| Fetch (W1) | `JobAlert.Workers/Fetch/FetchWorker.cs` (timer), `FetchProcessor.cs` (the run), `SlotScheduler.cs` (due check) | done; checked once against the real Greenhouse API |
| Prepare (W2) | `JobAlert.Workers/Prepare/PrepareWorker.cs` and `PrepareProcessor.cs` | done |
| Send (W3) | `JobAlert.Workers/Send/SendWorker.cs` and `SendProcessor.cs` | done; real Brevo smoke test pending |
| Tables, constraints, indexes | `JobAlert.Infrastructure/Persistence/Configurations/*.cs` and `Migrations/` | done |
| Job search APIs, `IJobSearchApi` | `JobAlert.Infrastructure/Jobs/Search/`, `JobAlert.Workers/Fetch/JobApiFetch.cs`, `ApiCompanies.cs`, `JobStore.cs`; `JobAlert.Api/Admin/JobSearchAdmin.cs`; `frontend/src/components/AdminJobApis.tsx` | done; the Test button passed with real keys for all four, a full fetch with them is pending |
| Job boards, `IJobSource`, `IJobBoard` | `JobAlert.Core/Jobs/`, `JobAlert.Infrastructure/Jobs/GreenhouseJobSource.cs`, `JobAlert.Infrastructure/Jobs/Boards/`, `JobAlert.Workers/Fetch/FoundBoards.cs` | done |
| `IEmailSender` and Brevo SMTP sender | `JobAlert.Core/Email/`, `JobAlert.Infrastructure/Email/SmtpEmailSender.cs` | done |
| Google sign-in, session, admin role | `JobAlert.Api/Auth/`, `Controllers/AuthController.cs`, `MeController.cs`; `frontend/src/auth/`, `src/api/` | done; a test with a real Google client id is pending |
| Onboarding, dashboard, saved jobs, account deletion | `JobAlert.Api/Profile/`, `Controllers/DashboardController.cs`; `frontend/src/api/dashboard.ts`, `src/App.tsx` | done |
| Admin companies, roles, health | `JobAlert.Api/Admin/CompanyAdmin.cs`, `RoleAdmin.cs`, `HealthAdmin.cs`, `Controllers/Admin*Controller.cs`; `frontend/src/api/admin.ts`, `components/Admin*.tsx` | done |
| Admin users, activity log | `JobAlert.Api/Admin/UserAdmin.cs`, `ActivityAdmin.cs`; `frontend/src/components/AdminUsersTab.tsx`, `AdminActivityTab.tsx` | done |
| Unsubscribe | `JobAlert.Infrastructure/Email/UnsubscribeLinks.cs`, `Controllers/UnsubscribeController.cs`, the email templates; `frontend/src/components/UnsubscribeCard.tsx` | done |
| Bounce and complaint webhook | `JobAlert.Api/Email/BrevoEvents.cs`, `Controllers/BrevoWebhookController.cs` | done; a real Brevo call is pending |
| Admin insights | `JobAlert.Api/Admin/InsightsAdmin.cs`; `frontend/src/components/AdminInsightsTab.tsx` | done |
| Admin repair actions | `JobAlert.Api/Admin/AdminActions.cs`, `JobAlert.Workers/Fetch/ManualFetch.cs`; `AdminHealthTab.tsx`, `AdminUsersTab.tsx` | done |
