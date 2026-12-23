# Redline

*Know who to talk to.*

![The landing page: a real match under floodlights](docs/images/landing.png)

Redline follows how each player in a football squad trains, sleeps and moves, compares it with that player's own normal, and tells the coach in plain words who needs a conversation today. The science is one switch away.

- **For coaches:** two names in the morning and the reasons, a week planner, and a real match replayed in a 3D stadium.
- **For players:** their own week in their own words, a card, and control over who sees what.
- **For anyone:** drop in a run from Garmin, Strava or a phone and watch it in the stadium, or scan a code and run live.

![Match replay, following a sprinting player](docs/images/pulse.gif)

**[What we built](docs/WHAT_WE_BUILT.md)** explains every screen, the science, the privacy model and the code. **[The demo script](docs/DEMO_SCRIPT.md)** shows it off in three minutes. The original spec is in [docs/BUILD_BRIEF.md](docs/BUILD_BRIEF.md), and the science behind every formula and threshold is in [docs/research/sport-science-notes.md](docs/research/sport-science-notes.md).

> **Demo data.** Durban Breakers FC and every athlete in it are fictional. The season data is synthetic, generated deterministically (seed 2026). Redline never shows injury probabilities: its flags are context for staff to talk to the player.

## Status

All six phases of the brief are built, plus a redesign:
- **1. Foundations:** EF model, deterministic seeder, Docker Compose, CI.
- **2. Analytics engine:** every brief §5 metric, with hand-calculated tests at 98% coverage.
- **3. API + Command Centre + Player 360:** role-gated API with an audit log, and the React app.
- **4. The Pulse:** a real match of open tracking data replayed over SignalR onto a 3D and a 2D pitch, with live meters computed from positions.
- **5. Onboarding, athlete app, planner and RTP:**
  - **What-If Planner:** change next week and see each player's projected load (the same engine as history).
  - **Athlete onboarding:** a mobile magic-link flow with POPIA consent, a guardian gate for under-18s, a health screen, baseline tests and the Athlete Card.
  - **Athlete app:** an installable `/me` with the morning check-in, session RPE and a Consent Centre.
  - **Return-to-play board:** live criteria against each player's own pre-injury values, and a shared sign-off.
  - **Staff setup:** roster CSV import and thresholds.
  - **Data Trust:** how much of the data arrived.
- **6. Polish and ship:**
  - **Sign-in:** ASP.NET Core Identity accounts and JWT bearer tokens, plus a one-click demo sign-in on the local stack.
  - **Weekly report:** one printable page per week.
  - **Return to play:** a sign-off now records the player's own view, and the athlete sees their own return to play.
  - **Consent at 18:** a guardian's consent stops counting once the athlete turns 18.
  - **Reduced motion, accessibility and speed:** checked on every main page (see [Quality](#quality)).
  - **Opening page and design pass:** a real match plays behind the sign-in, The Pulse became a floodlit stadium, and one thing leads on every screen.
  - **Demo:** the [3-minute demo script](docs/DEMO_SCRIPT.md).

- **7. Redesign:**
  - **Landing page:** a scroll film made from one real passage of play.
  - **Plain and Science:** every screen speaks everyday words first, with the numbers behind one switch.
  - **One dot per player:** the dot you click travels to that player on the next screen.
  - **Your run:** GPX, TCX and CSV files replayed in the stadium.
  - **Live:** phones on the big screen over SignalR.
- **8. Ready for the internet:**
  - **Public mode:** anyone can try every role, and the server refuses to save anything. Limits per visitor, no open database, its own https certificate.
  - **One-command deploy:** `scripts/deploy.ps1` puts it on a small ARM or Intel server ([how](docs/HOSTING.md)).
  - **Planner, return to play, replay and data trust in plain words,** and a proper menu on phones.

## Run it

Requires Docker Desktop (plus the .NET 10 SDK and Node 24 for development).

```powershell
docker compose up -d
```

This starts PostgreSQL, runs the seeder once (migrations, data and a printed sanity report), then the API and the web app. Open **http://localhost:8090**. The first page is the landing page; **Open the demo** signs you in. The API is on http://localhost:8080 (`/health`, `/scalar`). If 8080 is taken, set `REDLINE_API_PORT` in a `.env` file (see `.env.example`).

**Try these:**
- **Your run.** Open http://localhost:8090/run without signing in and press **Try the sample run**, or drop in your own file.
- **Live phones.** With phones on the same Wi-Fi, run `.\scripts\live.ps1`. It opens the secure page (port 8443) that phones need to share location. The certificate is the demo's own, so the phone shows a warning the first time.
- **Onboarding.** As Head of Performance, open Setup and create an invite link for Kayden (17). Open the link at phone size: consent, the guardian's page, baseline tests and his Athlete Card.
- **Athlete app.** Switch to Athlete to see `/me`: the morning check-in, session ratings and My privacy. Switching a consent off takes effect for staff at once.
- **Return to play.** Liam stands on the fourth of five steps, with how much has come back underneath. He returns to performance only after the Physio and the Head of Performance have both signed off (switch roles to sign as each).
- **Planner.** Drag a day down and watch the squad's dots move, or try the lighter week it suggests for Sipho.

**Match replay** (`/pulse`) replays one A-League match of SkillCorner open tracking data with fictional names. It plays by itself: try 4× or 16×, jump to a sprint, and tap a player to follow them. The live meters (distance, HSR, sprint, accels/decels, speed; the full table is under Science) are computed from the positions as the replay plays, and at the end they match the backend's post-session summary. Broadcast tracking covers 69% of the match: the cut-aways are skipped and shown on the timeline, and off-camera players are faded.

**Signing in.** Every page needs a sign-in (ASP.NET Core Identity accounts, JWT bearer tokens checked by the API on every request). On the local demo stack the sign-in page also offers **demo sign-in**: one click signs you in as a role, and the role menu at the top right switches role the same way, so you can watch health data disappear for the Coach. Three demo staff accounts (`performance@`, `coach@` and `physio@durbanbreakers.example`) can also sign in with email and password; the password is `REDLINE_DEMO_STAFF_PASSWORD` in `.env.example`. A player creates their own login at the end of onboarding. This setup is for your own computer. To put Redline on the internet, use the public mode in [docs/HOSTING.md](docs/HOSTING.md): it keeps the one-click sign-in, and saves nothing.
- **Head of Performance:** everything except clinical notes and health-screen answers. Configures thresholds, imports the roster, invites athletes, and gives the performance sign-off.
- **Coach:** readiness status, availability, load and jump tests. No readiness index, wellness or HRV values, medical data, RTP board or Data Trust (the API returns 403), and never the reason data is missing.
- **Physio:** everything, including clinical injury notes and health screens. Moves RTP cases, records a doctor's clearance, and gives the physio sign-off.
- **Athlete:** only their own data, in the athlete app (`/me`).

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

## Quality

- **Tests:** 308 .NET tests and 87 web tests. 23 browser tests cover every main page and click through the whole demo.
- **Accessibility:** no automated WCAG 2.1 AA violations (axe) on the main pages; reduced motion is honoured and tested.
- **Speed:** Lighthouse performance is 97–100 on all twelve pages measured (the middle of three runs each, on a quiet laptop). The 3D match replay drops when the machine is busy: 77 in an earlier run. Accessibility scores 100, except 96 on the planner and sometimes the replay: while their dots and names slide past each other, some are briefly too close together to tap.

```powershell
cd web; npm run e2e
```

```powershell
cd web; node scripts/lighthouse.mjs
```

Both need the demo running, and use the installed Edge. `node scripts/screenshots.mjs` retakes the pictures in `docs/images`, and `node scripts/record-video.mjs` films a tour of under two minutes to `docs/video/redline-demo.mp4` (not kept in the repository).

## Layout

```
src/   Redline.Domain · Redline.Analytics · Redline.Infrastructure · Redline.Api · Redline.Seeder
tests/ Redline.Analytics.Tests · Redline.Seeder.Tests · Redline.Api.Tests
web/   React 19 + Vite + TypeScript (landing film, Today, player page, match replay, your run, live, planner, onboarding, /me, RTP, Data Trust, Setup)
data/  tracking/ (normalised open tracking data for The Pulse; raw downloads in tracking/raw are git-ignored)
docs/  WHAT_WE_BUILT.md · DEMO_SCRIPT.md · HOSTING.md · BUILD_BRIEF.md · research/sport-science-notes.md · images/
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

- **Match replay** and the landing page use tracking data from [SkillCorner open data](https://github.com/SkillCorner/opendata) (MIT licence, © 2020 SkillCorner): A-League 2024/25 match 2017461, broadcast tracking at 10 fps. Real player names and ids are not kept; the replay shows fictional names, the landing page shows none, and neither is part of the squad's season data. See [data/tracking/README.md](data/tracking/README.md).
- [Metrica Sports sample data](https://github.com/metrica-sports/sample-data) (acknowledgement requested) can be imported with the same tool.
- The app footer carries the same credit.
