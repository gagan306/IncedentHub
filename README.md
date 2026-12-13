# IncidentHub

Open-source endpoint monitoring, incident response and public status platform.
Self-hostable, with a Platform Manager console, an organization workspace and a public status page.

This repository is being built chunk by chunk from the development plan. **Chunks 0–8 are complete**: project skeleton, login and access model, platform console and endpoint inventory, the monitoring worker, uptime history, the organization workspace, incident management, real-time updates with notifications, and public status pages.

## Project layout

```
incidenthub/
├── backend/
│   ├──  IncidentHub.slnx              # .NET solution
│   ├── Dockerfile                    # builds and runs the API
│   ├── src/IncidentHub.Api/           # ASP.NET Core Web API (the backend)
│   │   ├── Program.cs                # startup, PostgreSQL pool, CORS, /api/health
│   │   └── appsettings.json           # configuration (no secrets)
│   └── tests/IncidentHub.Api.Tests/   # xUnit tests
├── frontend/
│   ├── Dockerfile                    # builds React, serves it with nginx
│   ├── nginx.conf                    # static files + proxy /api to the API
│   ├── vite.config.ts                # Vite + Tailwind, dev proxy to :5000
│   └── src/App.tsx                    # system health page
├── docker-compose.yml                # PostgreSQL + API + web
├── .env.example                      # copy to .env
└── .github/workflows/ci.yml           # build and test on every push / PR
```

Plain-language map:

- **backend** is the .NET API. `Program.cs` wires it together.
  - `Data/` holds the EF Core entities, database context and migrations.
  - `Features/` holds one folder per product area (Auth, Platform, Organizations, Monitoring, Incidents, Realtime, Notifications, StatusPages).
  - `Monitoring/` holds the background worker, the HTTP checker and the SSRF guard.
- **frontend** is the React + TypeScript app with Tailwind CSS.
  - `layouts/` has the platform console and organization workspace shells.
  - `pages/` has the login, platform, organization and monitor history screens.
  - `lib/` has the API client, auth context and formatting helpers.
- **docker-compose.yml** starts the database, API and web server together.
- **.github/workflows/ci.yml** runs builds and tests automatically.

## Run everything with Docker

Requires Docker with the Compose plugin.

```bash
cp .env.example .env     # optional, defaults work for local use
docker compose up --build
```

Then open:

- Web app: http://localhost:8080
- API health: http://localhost:5000/api/health
- PostgreSQL: localhost:5432

The first platform manager is created on startup from these variables (defaults shown):

- Email: `admin@incidenthub.local`
- Password: `ChangeMe123!`

Change them in `.env` before exposing the installation to anyone.

The database schema is migrated automatically when the API starts.

Stop it with `docker compose down` (add `-v` to also delete the database volume).

## Local development (without Docker for the app)

PostgreSQL can still come from Docker:

```bash
docker compose up -d db
```

Backend (http://localhost:5000):

```bash
cd backend
dotnet run --project src/IncidentHub.Api
```

Frontend (http://localhost:5173, proxies `/api` to the backend):

```bash
cd frontend
npm install
npm run dev
```

Set the database connection for the backend with an environment variable:

```bash
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=incidenthub;Username=incidenthub;Password=incidenthub"
```

Without a connection string, Development uses an in-memory store (data is lost on restart). Other environments refuse to start without a database.

## Tests

```bash
# Backend
cd backend && dotnet test

# Frontend
cd frontend && npm run lint && npm run build
```

## CI

`.github/workflows/ci.yml` runs on every push to `main` and every pull request:

1. Backend restore, build and `dotnet test`.
2. Frontend `npm ci`, lint and production build.
3. `docker compose build` to prove both images build.

## Configuration

| Variable | Purpose | Default |
| --- | --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string | empty |
| `POSTGRES_USER` / `POSTGRES_PASSWORD` / `POSTGRES_DB` | database credentials for Compose | `incidenthub` |
| `API_PORT` / `WEB_PORT` / `DB_PORT` | host ports | `5000` / `8080` / `5432` |
| `PLATFORM_MANAGER_EMAIL` / `PLATFORM_MANAGER_PASSWORD` | bootstrap platform manager | `admin@incidenthub.local` / `ChangeMe123!` |

Monitoring only allows ports 80 and 443 by default (`Monitoring:AllowedPorts`). Private, loopback, link-local and cloud-metadata addresses are blocked, and DNS results are checked again at connection time to reduce DNS rebinding risk.

## What works now

- Cookie login, registration, logout, password hashing (PBKDF2) and platform-manager separation.
- Organization membership with Owner/Member roles, invitations with links, removal, leaving and ownership transfer.
- Platform console: organizations, services, monitors, monitoring limits, worker status, audit history and email delivery log.
- HTTP/HTTPS monitoring worker with intervals, timeouts, expected status, failure/recovery thresholds and SSRF protection.
- Uptime history (24 hours, 7 days, 30 days, 90 days) and paginated check history.
- Organization workspace: overview, services, incidents and settings.
- Incident management: severity, status flow, affected services, incident commander, internal notes vs public updates and an append-only timeline.
- Real-time updates over SignalR (organization-scoped groups) and background email notifications with deduplication and retry.
- Public status page per organization: overall status, service groups, uptime, 24-hour history strip, active incidents with public updates and resolved-incident history.

The default email sender only writes to the application log (`LogEmailSender`). Replace its registration in `Program.cs` with an SMTP or provider implementation to deliver real email; queued messages, retries and deduplication already work.

Not built yet: outside issue reports and subscriptions, maintenance windows, postmortems, webhooks and production hardening (chunks 9–12).

## Build status

- [x] Chunk 0 — project setup, health endpoint, Docker, CI
- [x] Chunk 1 — login, platform manager and organization access
- [x] Chunk 2 — platform manager dashboard and endpoint inventory
- [x] Chunk 3 — endpoint monitoring worker
- [x] Chunk 4 — monitoring dashboard and uptime history
- [x] Chunk 5 — organization workspace and members
- [x] Chunk 6 — incident management
- [x] Chunk 7 — real-time updates and notifications
- [x] Chunk 8 — public status pages
- [ ] Chunk 9 — outside issue reports and subscriptions
- [ ] Chunk 10 — maintenance, public updates and postmortems
- [ ] Chunk 11 — webhooks and external alerts
- [ ] Chunk 12 — production readiness and open-source release
