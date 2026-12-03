# Job Alert App

Users sign in with Google, save their job preferences, and receive emails of fresh job openings at the times they choose. Jobs come from the public Greenhouse Job Board API for a company list that admins maintain from a UI.

This repo is currently a **skeleton only**: folder structure, project scaffolding and Docker. Business logic, database schema, auth, workers and UI screens are not implemented yet. The full design is in the High-Level Design document (`Job-Alert-App-HLD.pdf`, draft v1).

## Tech stack

| Layer     | Choice                                                                 |
|-----------|------------------------------------------------------------------------|
| Frontend  | React + TypeScript, built with Vite, served by nginx                   |
| Backend   | ASP.NET Core (.NET 8) modular monolith, EF Core + Npgsql               |
| Database  | PostgreSQL 16                                                          |
| Container | docker-compose with 3 services: `frontend`, `backend`, `db`            |

## Repo layout

```
backend/
  JobAlert.sln
  Dockerfile
  src/
    JobAlert.Api            ASP.NET Core Web API (Program.cs, /health)
    JobAlert.Core           domain types (empty for now)
    JobAlert.Infrastructure EF Core / Npgsql data access (references Core)
    JobAlert.Workers        FetchWorker and NotifyWorker (references Core, Infrastructure)
  tests/
    JobAlert.Core.Tests     xUnit placeholder test
    JobAlert.Api.Tests      xUnit test calling /health via WebApplicationFactory
frontend/                   Vite React-TS app, Dockerfile, nginx.conf
  src/{api,auth,pages,components,test}
docs/                       design documents
docker-compose.yml          frontend + backend + db
.env.example                every environment variable with dummy values
```

Project references: `Api -> Core, Infrastructure, Workers`; `Infrastructure -> Core`; `Workers -> Core, Infrastructure`.

## Run locally with Docker

```bash
cp .env.example .env
docker compose up --build
```

Podman works too: run `podman machine start` once, then `podman compose up --build`.

- Frontend: http://localhost/
- Health check through the nginx proxy: http://localhost/api/health (returns 200)

Only the `frontend` container is published to the host (port 80). The backend is reachable only through nginx (`/api/` is proxied to `backend:8080`), and PostgreSQL port 5432 is **not** published. Database data lives in the named volume `pgdata`.

`.env` is gitignored. Backend settings use ASP.NET Core's double-underscore form (for example `ConnectionStrings__Default`, `Workers__Enabled`). The workers are registered only when `Workers__Enabled=true`.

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

Razorpay billing, resume analysis, on-demand runs, other job sources (Lever, Ashby, Adzuna), Redis or a message broker, Prometheus and Grafana. See the HLD for details.
