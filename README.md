# Fletchwisee

Users sign in with Google, save their job preferences, and receive emails of fresh job openings at the times they choose. Jobs come from job search APIs (Adzuna, Google Jobs, JSearch, Bright Data) and from the public job boards (Greenhouse, Lever, Ashby, SmartRecruiters, Workday) of a company list. Admins manage both from a UI.

Work in progress. In place: the database schema (25 tables), startup recovery statements A to F, job fetching (W1), email preparation (W2) and sending (W3), Google sign-in, all six onboarding steps (Free plan only), the user dashboard, which loads with a single API call (paid plans choose up to 3 alert times there, and Premium can ask for an email with new jobs at any time), and the admin pages for health, companies, roles, users, plans and payments, insights, the activity log and the settings (admins only). Paid plans work through Razorpay Subscriptions (our own payment page; the webhook gives the plan, and a receipt email follows). Every email has an unsubscribe link, and a Brevo webhook records bounces and spam complaints. See [docs/frontend.md](docs/frontend.md) for what is built and what is mocked. The full design is in the High-Level Design document (`Job-Alert-App-HLD.pdf`, draft v1).

## Tech stack

| Layer     | Choice                                                                 |
|-----------|------------------------------------------------------------------------|
| Frontend  | React + TypeScript, Tailwind CSS, built with Vite, served by nginx     |
| Backend   | ASP.NET Core (.NET 8) modular monolith, EF Core + Npgsql               |
| Database  | PostgreSQL 16                                                          |
| Container | docker-compose with 3 services: `frontend`, `backend`, `db`            |

## Repo layout

```
backend/
  JobAlert.sln
  Dockerfile
  src/
    JobAlert.Api            ASP.NET Core Web API (Program.cs, /health, sign-in, dashboard)
    JobAlert.Core           domain types (empty for now)
    JobAlert.Infrastructure EF Core / Npgsql data access (references Core)
    JobAlert.Workers        startup recovery and the three workers (references Core, Infrastructure)
      Recovery/             W0 StartupRecoveryService
      Fetch/                W1 FetchWorker, FetchOptions
      Prepare/              W2 PrepareWorker, PrepareProcessor, PrepareOptions
      Send/                 W3 SendWorker, SendProcessor, SendOptions, email templates
  tests/
    JobAlert.Core.Tests     xUnit placeholder test
    JobAlert.Api.Tests      xUnit tests of the endpoints (needs Docker)
frontend/                   Vite React-TS app, Dockerfile, nginx.conf, security-headers.conf
  src/{api,auth,pages,components,data,lib,test}
docs/                       design documents: backend-architecture.md, frontend.md, schema.md, workers.md, flows.md, job-sources.md
.claude/CLAUDE.md           briefing for Claude Code, links to the docs above
docker-compose.yml          frontend + backend + db
.env.example                every environment variable with dummy values
```

Project references: `Api -> Core, Infrastructure, Workers`; `Infrastructure -> Core`; `Workers -> Core, Infrastructure`.

## Run locally with Docker

```bash
cp .env.example .env
# set Jwt__Key in .env to the output of: openssl rand -base64 48
# set Encryption__Key in .env to the output of: openssl rand -base64 32
docker compose up --build
```

The backend does not start with the dummy keys, because anyone could use them to forge a session or read phone numbers. Keep `Encryption__Key` safe and do not change it: phone numbers saved with another key cannot be read any more. Sign-in also needs a real `Google__ClientId`; see [docs/backend-architecture.md](docs/backend-architecture.md#sign-in).

Podman works too: run `podman machine start` once, then `podman compose up --build`.

- Frontend: http://localhost/
- Health check through the nginx proxy: http://localhost/api/health, or http://localhost/health (returns 200)

Only the `frontend` container is published to the host (port 80). The backend is reachable only through nginx (`/api/` is proxied to `backend:8080`), and PostgreSQL port 5432 is **not** published. Database data lives in the named volume `pgdata`.

Before taking live payments, set `Business__Name`, `Business__Email`, `Business__Phone` and `Business__Address` in `.env` and rebuild: they appear on the policy pages at `/legal/terms`, `/legal/privacy`, `/legal/refunds` and `/legal/contact`, which Razorpay checks.

`.env` is gitignored. Backend settings use ASP.NET Core's double-underscore form (for example `ConnectionStrings__Default`, `Workers__Enabled`). The workers are registered only when `Workers__Enabled=true`.

## Workers

Workers never call each other. They only read and write tables, through two queues:

```
Job boards, Adzuna, Google Jobs, JSearch, Bright Data
           -> W1 fetch -> jobs, job_roles, fetch_runs, companies
                       -> notification_schedule (pending, at the user's time)   QUEUE 1
              W2 prepare (claims due rows, every 1 min)
                       -> email_deliveries (ready) + user_job_deliveries         QUEUE 2 (outbox)
              W3 send (claims with SKIP LOCKED, every 150 s)
                       -> email provider -> sent / retry / failed
W0 startup recovery runs once, first: migrations, then repairs stuck rows in both queues
```

| # | Worker | Runs | Job | Status |
|---|--------|------|-----|--------|
| W0 | `StartupRecoveryService` | once at start | migrate, repair stuck rows | migrations and statements A to F done |
| W1 | `FetchWorker` | checks every minute, fetches at 3 slot times | jobs in, role matches stored, slots planned | done |
| W2 | `PrepareWorker` | every 1 minute | match jobs to each due user, create the email record | done |
| W3 | `SendWorker` | every 150 seconds, until nothing is due | send via Brevo SMTP, retry, record the result | done, smoke test pending |
| W4 | `BillingExpiryWorker` | every hour | return expired paid plans to Free | done |
| W5 | `ReceiptWorker` | every minute | email a receipt for each new payment | done |
| W6 | `CleanupWorker` | once a day | delete old closed jobs, emails, fetch runs, activity and webhook ids | done |
| W7 | `MonitorWorker` | every 5 minutes | email the admins when something breaks, and a daily report at 21:00 | done |

The detailed steps of each worker are in the XML comments on its class. Settings are in the `Fetch`, `JobApis`, `Prepare`, `Send`, `Recovery`, `Cleanup` and `Monitor` sections of `appsettings.json`.

Status flow of `notification_schedule`: `idle -> pending -> processing -> idle` (back to `pending` on error, `failed` after 3 attempts).
Status flow of `email_deliveries`: `ready -> sending -> sent -> bounced | complained` (`sending -> ready` on retry, `sending -> failed` after 5 attempts).

## Monitoring

- **Admin alerts by email.** Every active admin gets an email when a slot's fetch did not run, a fetch is stuck, alerts or emails wait more than 30 minutes, 10 or more emails fail in an hour, or the API has 5 or more server errors in 15 minutes. Each problem is emailed once (a lasting one at most once an hour). The fetch worker also emails when a company keeps failing or a whole run fails. Details in [docs/workers.md](docs/workers.md#w7-health-monitor).
- **Daily report** at 21:00 India time: for each of the three slots, the fetch result and the emails sent, waiting and failed, plus API errors, new users and payments. Its subject says "all clear" or lists the problems. No report means the backend or its email is down.
- **Uptime.** Nothing inside the app can report that the whole server is down. Point a free outside monitor (for example UptimeRobot or Better Stack) at `https://<your domain>/api/health` every 5 minutes. It answers 200, or 503 when the API cannot reach the database.
- Alerts need `Email__FromAddress`, `Email__MessageIdDomain` and at least one admin (`Admin__Emails`).

## Job sources

The fetch worker reads two kinds of sources, three times a day. An admin switches each one on or off under **Settings, Job search APIs** (`/admin/settings`); nothing about them is in `.env`.

| Source | Needs | First setting, searches in one fetch | Monthly limit |
|---|---|---|---|
| Job boards: Greenhouse, Lever, Ashby, SmartRecruiters, Workday | nothing; the companies are in the Catalog | every active company | none |
| Adzuna | app id and app key from [developer.adzuna.com](https://developer.adzuna.com) | 25 | 2,500 |
| Google Jobs, through SerpApi | API key from [serpapi.com](https://serpapi.com) | 2 | 250 |
| JSearch, on RapidAPI | API key from [rapidapi.com](https://rapidapi.com) | 1 | 100 |
| Google Jobs, through Bright Data | API key from [brightdata.com](https://brightdata.com/products/serp-api), with a SERP API zone (`serp_api1` unless you enter another) | 55 | 5,000 |

- **Setting them up, limits and key dates:** [docs/job-sources.md](docs/job-sources.md).
- **To start one:** enter its key, press Test (one real search, nothing is stored), and the next fetch uses it. Without a key an API is not used.
- **Limits.** Three fetches a day, so 25 means 75 searches a day and about 2,250 a month. The card shows the calls of this month and warns when the estimate is over the monthly limit. An API stops at its limit until the next month (UTC). Set both numbers to what your account allows.
- **Boards by themselves.** When a job an API found links to one of the five kinds of boards, the company gets that board in the Catalog, and the next fetch reads it. Companies an admin switched off stay off.
- **What is searched** (search words, countries, places, age of the jobs) is on the same page. Which jobs are kept is decided by one thing only: the title must match a role of the Catalog.
- Keys are encrypted with `Encryption__Key` and never shown again. With another `Encryption__Key` they must be entered again.

## Before going live

- Run it on a real server with its own domain and HTTPS, not behind an ngrok tunnel.
- In `.env`: `App__PublicUrl` and `AllowedHosts` (the domain only; the API refuses requests for other hosts), `Email__MessageIdDomain` (the sending domain), `Email__WebhookKey`, `Razorpay__*` and `Business__*` (shown on the policy pages; they need a new frontend build).
- Set `Send__DailyLimit` to what the Brevo plan allows a day. The free plan's 300 is enough for about 300 free users, or 100 with three alerts a day; the admin Health page warns when users need more.
- Enter the keys of the job search APIs in the admin Settings and press Test on each.
- Keep the default fetch times (06:00, 12:00, 17:00). The backend logs a warning at startup for settings that are only right for testing.
- Check for known vulnerabilities: `npm audit --omit=dev` in `frontend/`, `dotnet list package --vulnerable --include-transitive` in `backend/`.

## Startup recovery

When `Workers__Enabled=true`, the backend runs a recovery step at startup, before the fetch, prepare and send workers start. It applies pending EF Core migrations, then repairs `notification_schedule` rows left in a bad state by a crash or downtime, in one transaction:

1. `processing` rows locked longer than `StuckAfterMinutes` with attempts left go back to `pending`.
2. `processing` rows locked longer than `StuckAfterMinutes` with `MaxAttempts` or more attempts become `failed`.
3. `pending` rows overdue by more than `StaleAfterHours` become `idle` (skipped, not sent late).

Also done: D) stuck `sending` emails go back to `ready` or become `failed`, E) stale `ready` emails become `failed`, F) orphan `running` fetch runs become `failed`. For D and E the jobs are released by deleting that delivery's `user_job_deliveries` rows.

Rows that are not stuck long enough at startup are repaired later: the prepare and send workers repeat steps 1, 2 and D before each run.

It logs one line, for example `Startup recovery done: 0 reset, 0 failed, 0 skipped`. If the database is unreachable the backend fails to start. Thresholds are in the `Recovery` section of `backend/src/JobAlert.Api/appsettings.json` (defaults 15 minutes, 3 hours, 3 attempts). With workers disabled (for example API-only), neither migrations nor recovery run.

## Run without Docker

Backend (needs the .NET 8 SDK):

```bash
cd backend
dotnet run --project src/JobAlert.Api    # http://localhost:8080/health
```

Frontend (needs Node 20+):

```bash
cd frontend
npm ci
npm run dev                              # proxies /api to http://localhost:8080
```

For Google sign-in, copy `frontend/.env.example` to `frontend/.env.local` and set the client id. The only way in is Google sign-in, so the backend must be running (port 8080 for `npm run dev`).

## Tests

```bash
# backend
cd backend
dotnet build -c Release
dotnet test -c Release

# frontend
cd frontend
npm ci
npm run lint
npm test          # vitest run
npm run build
```

## Out of scope for now

Resume analysis, on-demand runs, other job boards (Lever, Ashby), Redis or a message broker, Prometheus and Grafana. See the HLD for details.
