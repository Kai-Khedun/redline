# Redline

*Know who's on the edge, before they go over it.*

Redline is a sport-science athlete-intelligence demo for a football squad: onboarding, load tracking, wellness, explainable readiness, a live tracking replay and a What-If week planner. The full spec is in [docs/BUILD_BRIEF.md](docs/BUILD_BRIEF.md), and the science behind every formula and threshold is in [docs/research/sport-science-notes.md](docs/research/sport-science-notes.md).

> **Demo data.** Durban Breakers FC and every athlete in it are fictional. The season data is synthetic, generated deterministically (seed 2026). Redline never shows injury probabilities: its flags are context for staff to talk to the player.

## Status

Phases 1–3 of 6 are done:
- **1. Foundations:** EF model, deterministic seeder, Docker Compose, CI.
- **2. Analytics engine:** every brief §5 metric, with hand-calculated tests at 99% coverage.
- **3. API + Command Centre + Player 360:** role-gated API with an audit log, and the React app.

Still to come: The Pulse (4); onboarding, athlete app, planner and RTP board (5); real auth and polish (6).

## Run it

Requires Docker Desktop (plus the .NET 10 SDK and Node 24 for development).

```powershell
docker compose up -d
```

This starts PostgreSQL, runs the seeder once (migrations, data and a printed sanity report), then the API and the web app. Open **http://localhost:8090**. The API is on http://localhost:8080 (`/health`, `/scalar`). If 8080 is taken, set `REDLINE_API_PORT` in a `.env` file (see `.env.example`).

Switch roles with the menu at the top right. The API enforces the role sent in the `X-Demo-Role` header; real authentication arrives in Phase 6.
- **Head of Performance:** everything except clinical notes.
- **Coach:** readiness status, availability and load. No readiness index, wellness or HRV values, or medical data (the API returns 403).
- **Physio:** everything, including clinical injury notes.
- **Athlete:** only their own data.

Develop the web app against a locally running API:

```powershell
dotnet run --project src/Redline.Api --urls http://localhost:5206
```

```powershell
cd web; npm install; npm run dev
```

Seeder report only (no database):

```powershell
dotnet run --project src/Redline.Seeder -- --seed 2026 --weeks 20 --no-db
```

Tests (the integration tests need Docker running):

```powershell
dotnet test
```

```powershell
cd web; npm test
```

## Layout

```
src/   Redline.Domain · Redline.Analytics · Redline.Infrastructure · Redline.Api · Redline.Seeder
tests/ Redline.Analytics.Tests · Redline.Seeder.Tests · Redline.Api.Tests
web/   React 19 + Vite + TypeScript (Command Centre, Player 360)
docs/  BUILD_BRIEF.md · research/sport-science-notes.md
```

## The demo season

20 weeks ending on **Wednesday 2026-12-09** (the demo's "today"), Saturday matches plus three midweek fixtures. Four storylines are built into the data:

| Player | Story |
|---|---|
| Sipho Ndlovu (CM) | Benched for five weeks, then started twice in five days in a congested week: acute load well above chronic |
| Liam Petersen (RB) | Hamstring strain in week 9, now in return to sport |
| Thabo Mkhize (ST) | Normal training load, but sleep, stress and HRV well below his normal |
| Kayden Moodley (LW, 17) | Academy call-up 13 days ago: guardian consent, baselines still building |

## Credits

Open tracking data (Phase 4) will be credited here and in the app footer: SkillCorner open data (MIT) and Metrica Sports sample data (with acknowledgement).
