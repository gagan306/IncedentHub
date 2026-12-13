# IncidentHub

Open-source endpoint monitoring, incident response and public status platform.
Self-hostable, with a Platform Manager console, an organization workspace and a public status page.

This repository is being built chunk by chunk from the development plan. **Chunk 0 is complete**: project skeleton, health endpoint, PostgreSQL connection setup, Docker Compose and CI.

## Project layout

```
incidenthub/
├── backend/
│   ├── IncidentHub.sln               # .NET solution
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
- **frontend** is the React + TypeScript app with Tailwind CSS.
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
| `ConnectionStrings__Default` | PostgreSQL connection string | empty (health reports "not configured") |
| `POSTGRES_USER` / `POSTGRES_PASSWORD` / `POSTGRES_DB` | database credentials for Compose | `incidenthub` |
| `API_PORT` / `WEB_PORT` / `DB_PORT` | host ports | `5000` / `8080` / `5432` |

Never commit real secrets. Use `.env` locally and a secret store in production.

## Build status

- [x] Chunk 0 — project setup, health endpoint, Docker, CI
- [ ] Chunk 1 — login, platform manager and organization access
- [ ] Chunk 2 — platform manager dashboard and endpoint inventory
- [ ] Chunk 3 — endpoint monitoring worker
- [ ] Chunk 4 — monitoring dashboard and uptime history
- [ ] Chunk 5 — organization workspace and members
- [ ] Chunk 6 — incident management
- [ ] Chunk 7 — real-time updates and notifications
- [ ] Chunk 8 — public status pages
- [ ] Chunk 9 — outside issue reports and subscriptions
- [ ] Chunk 10 — maintenance, public updates and postmortems
- [ ] Chunk 11 — webhooks and external alerts
- [ ] Chunk 12 — production readiness and open-source release
