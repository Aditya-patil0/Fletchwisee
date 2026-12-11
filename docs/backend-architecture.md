# Backend architecture

ASP.NET Core (.NET 8) modular monolith. PostgreSQL 16 through EF Core and Npgsql. One deployable (`JobAlert.Api`) that also hosts the background workers.

## Solution layout

```
backend/
  JobAlert.sln
  Dockerfile
  dotnet-tools.json                dotnet-ef 8.0.11 (local tool)
  src/
    JobAlert.Api                   Web API: Program.cs, /health, /api/health
      Auth/                        Google sign-in, session cookie, admin role
      Controllers/                 Auth, Me, AdminSettings
    JobAlert.Core                  Domain entities (no Npgsql or EF dependencies)
      Entities/                    One class per table; JobRoleMatch is the job_roles table
    JobAlert.Infrastructure        EF Core / Npgsql
      DependencyInjection.cs       AddInfrastructure: AddDbContext + UseSnakeCaseNamingConvention
      Persistence/
        AppDbContext.cs            DbSets; applies all IEntityTypeConfiguration from the assembly
        Configurations/            Core / Jobs / Notifications / BillingAndAudit configurations
        Migrations/                Committed EF Core migrations and the model snapshot
    JobAlert.Workers               W0 recovery and the W1 to W3 background workers
      Recovery/  Fetch/  Prepare/  Send/
  tests/
    JobAlert.Core.Tests            xUnit (placeholder)
    JobAlert.Api.Tests             xUnit, endpoints through WebApplicationFactory<Program>, with Postgres
    JobAlert.Workers.Tests         xUnit, email template renderer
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
- **Raw SQL** only where LINQ cannot express the feature: `FOR UPDATE SKIP LOCKED`, advisory locks, `unnest`, `phraseto_tsquery`, `ON CONFLICT`. Always parameterised.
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
| `Google:ClientId` | `Google__ClientId`. Until it is real, sign-in returns 503. Docker also builds it into the frontend, so rebuild after changing it |
| `Jwt:Key` | `Jwt__Key`. Secret, at least 32 characters. The app does not start with a short key or the dummy one. Changing it signs everyone out |
| `Jwt:LifetimeDays` | `appsettings.json`, 7. How long a session lasts |
| `Admin:Emails` | `Admin__Emails`, comma-separated. These users become admin when they sign in |
| `Email` (Brevo SMTP: host, port, security, `FromAddress`, `FromName`, `MessageIdDomain`) | `appsettings.json`. Secrets `Email__Smtp__Username`, `Email__Smtp__Password` |
| `Workers:Enabled` | `Workers__Enabled`. Workers, recovery and automatic migrations run only when true |
| `Fetch`, `Greenhouse`, `Prepare`, `Send`, `Recovery` | `appsettings.json`. Details in [workers.md](workers.md) |

`VITE_RESUME_ENABLED` is for the frontend only; see [frontend.md](frontend.md#switching-features-on).

`.env` is gitignored; `.env.example` lists every variable with dummy values. With workers disabled (API only), neither migrations nor recovery run.

## Sign-in

Google sign-in only. Code is in `JobAlert.Api/Auth/`; the sequence is in [flows.md](flows.md#sign-in-and-onboarding).

- **Google token.** The signature, issuer, audience (`Google:ClientId`) and expiry are checked, and Google must have verified the email.
- **Finding the user.** By `google_sub`, never by email. A different Google account with an email that is already in use gets 409.
- **Session.** A JWT with only the user id, in the cookie `fletchwise_session`: httpOnly, SameSite=Strict, and Secure outside Development. SameSite is also the protection against CSRF, so do not loosen it.
- **Checked on every request.** The user is read from the database each time. Disabling a user or removing the admin role works at once.
- **Logout** clears the cookie. A copied token stays valid until it expires.
- **Closed by default.** Every endpoint needs a session unless it is marked `[AllowAnonymous]`. Admin endpoints add `[Authorize(Roles = "admin")]`.
- **First admin.** Put the email in `Admin__Emails` and sign in. Removing it from the list later does not remove the role.
- **Not built yet:** rate limiting. Behind nginx it needs the forwarded client address.

To get a client id: Google Cloud console, APIs & Services, Credentials, Create OAuth client ID, type "Web application". Add the site's address as an authorized JavaScript origin (`http://localhost` and `http://localhost:5173` for local work). No client secret is needed.

## Planned abstractions (not created yet)

| Name | Project | Purpose |
|------|---------|---------|
| `IJobSource` | Core | **Done.** `GetJobsAsync(company)` returns the jobs or a failure kind. `GreenhouseJobSource` (typed `HttpClient`) in Infrastructure/Jobs; faked in tests |
| `IEmailTemplateRenderer` | Core | **Done.** Renders html and text bodies by plan. Implementation `EmailTemplateRenderer` in Workers/Send, templates embedded from `Send/Templates/*.html` |
| `IEmailSender` | Core | **Done.** `SmtpEmailSender` (MailKit, Brevo SMTP relay) in Infrastructure/Email; a fake in tests. Returns Accepted, Transient or Permanent |

## Endpoints

| Route | Status |
|-------|--------|
| `GET /health`, `GET /api/health` | Done, returns `{ "status": "healthy" }` |
| `POST /api/auth/google` | Done. Body `{ "credential": "<Google ID token>" }`. Sets the session cookie and returns the user. 401 invalid token, 403 disabled user, 409 email in use, 503 Google not set up or not reachable |
| `POST /api/auth/logout` | Done. Clears the cookie, 204 |
| `GET /api/me` | Done. Id, email, name, photo, plan, role and `onboardingCompleted`. 401 without a session |
| `GET /api/admin/settings` | Done, admins only. The running app settings, with secrets masked. Connection string, `Jwt` and environment variables are left out. Read-only; editing comes later |
| Preferences, other admin endpoints, bounce and unsubscribe webhooks | Not started |

## CI

`.github/workflows/tests.yml` runs on every pull request and on pushes to main and dev. The backend job builds `JobAlert.sln` in Release and runs `dotnet test` for each project matching `backend/tests/*/*.csproj`; the Testcontainers tests need Docker, which GitHub-hosted Linux runners provide. The frontend job runs `npm ci`, `lint`, `test` and `build`. To make the check required, turn on branch protection in the repo settings and require the two jobs.

## Docker

`docker-compose.yml` has three services: `frontend` (nginx on port 80, proxies `/api/` to the backend), `backend` (port 8080, not published) and `db` (Postgres 16, port not published, named volume `pgdata`).
