# Redline

*Know who's on the edge, before they go over it.*

Redline is a sport-science athlete-intelligence demo for a football squad: onboarding, load tracking, wellness, explainable readiness, a live tracking replay and a What-If week planner. The full spec is in [docs/BUILD_BRIEF.md](docs/BUILD_BRIEF.md), and the science behind every formula and threshold is in [docs/research/sport-science-notes.md](docs/research/sport-science-notes.md).

> **Demo data.** Durban Breakers FC and every athlete in it are fictional. The season data is synthetic, generated deterministically (seed 2026). Redline never shows injury probabilities: its flags are context for staff to talk to the player.

## Status

Phase 1 (foundations) of 6: solution, EF Core model and migrations, deterministic seeder, Docker Compose and CI. The API is only a health-check host for now.

## Run it

Requires Docker Desktop and the .NET 10 SDK.

```powershell
docker compose up -d
```

This starts PostgreSQL, runs the seeder once (migrations, data and a printed sanity report), then starts the API on http://localhost:8080 (`/health`, `/scalar`). To see the sanity report:

```powershell
docker compose logs seeder
```

Run the seeder locally without a database (report only):

```powershell
dotnet run --project src/Redline.Seeder -- --seed 2026 --weeks 20 --no-db
```

Rebuild the database from scratch:

```powershell
dotnet run --project src/Redline.Seeder -- --seed 2026 --weeks 20 --reset
```

Tests (the integration test needs Docker running):

```powershell
dotnet test
```

## Layout

```
src/   Redline.Domain · Redline.Analytics · Redline.Infrastructure · Redline.Api · Redline.Seeder
tests/ Redline.Analytics.Tests · Redline.Seeder.Tests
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
