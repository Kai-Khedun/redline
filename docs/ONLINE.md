# The online copy

[kai-khedun.github.io/redline](https://kai-khedun.github.io/redline/) is Redline as a set of plain files. There is no server and no database behind it, so it costs nothing, can't be broken by a visitor, and is always awake. This page explains how a .NET app can work like that, and what is different from the full version.

## The idea

The web app asks the API questions. Online, the same questions get their answers from two places:

1. **Recorded answers.** When the copy is made, the real API runs once. A recorder signs in as every staff role and as each of the 25 players, asks everything the web app can ask, and writes down every answer. Refusals are written down too, so the Coach gets the same "not available for your role" the server gave.
2. **The real engine, in the browser.** Some answers can't be recorded, because the visitor decides the question: a changed week in the planner, a jump in the match, their own GPS file. For those, the C# code itself runs in the browser as WebAssembly. The match is measured once, when the copy is made; the browser's engine plays it, jumps around in it and reads out the totals. No formula was written a second time in JavaScript.

```
                 when the copy is made                       when someone visits
  season ──► API ──► recorder ──► answers (JSON) ─┐
                                                  ├──►  web app ──► the same screens
  C# engine ──────► WebAssembly ──────────────────┘
```

## What's different

| | Full version | Online copy |
|---|---|---|
| Screens, roles, wording | ✓ | the same |
| Planner, your run | worked out on the server | worked out in the browser, by the same code |
| Match replay | measured and played by the server | measured when the copy is made, played in the browser by the same code |
| Saving (check-ins, sign-offs, thresholds) | ✓ | switched off, and the page says so |
| Live phones | ✓ | left out: phones need a server to meet on |
| Onboarding a new player | ✓ | left out: it starts with an invite, and nothing can be saved |
| A log of who opened health data | ✓ | none: there is no server to keep one |
| Who decides what a role may see | the server, on every request | the server decided once, when the answers were recorded |

That last row matters. In the full version, a coach *can't* get medical data: the API refuses. Online, the answers for every role are public files, including the invented medical notes and health-screen answers. So is the planner's file: the players' sessions, effort ratings, and whether they agreed to share them. Anyone can open these files, whatever role they picked. That is fine for made-up players only.

**Never make an online copy from real people's data.** It would publish their health information. The recorder refuses a squad with imported players in it, but it can't recognise everything: see below.

## Where it is in the code

| File | What it does |
|---|---|
| `src/Redline.Api/Online/OnlineRecorder.cs` | Signs in as everyone and writes the answers down |
| `src/Redline.Api/Pulse/ReplayFile.cs` | Packs a prepared 97-minute match into 2 MB, in one-minute blocks |
| `src/Redline.Browser` | Compiles the engine for the browser. It shares the API's own source files |
| `web/src/online` | Decides who answers a request, and runs the engine on a second thread so the page stays smooth |
| `web/scripts/online.mjs` | Puts it all together in `web/dist-online` |
| `.github/workflows/online.yml` | Does everything from scratch on every push, tests the result, and publishes it |

## How we know it gives the same answers

- **The planner and your run:** checked by hand on 24 December 2026, not on every build. The browser's engine and the API were asked the same 35 questions, right and wrong ones. All 92,796 numbers in the answers were identical.
- **The match:** a test packs the match, unpacks it and compares frames across all of it, meters included. They are identical to what the server sends.
- **As a visitor:** six browser tests open the finished copy, visit every page, change a week, play the match and read a run. If one fails, nothing is published.

## Make it yourself

**Only do this with a freshly generated season.** The recorder writes down everything in the database, for every role, as files anyone can read. If you have filled in a health screen or kept a run of your own, those would be published too.

With the demo running (`docker compose up -d`), from the project folder:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:ConnectionStrings__Redline = "Host=localhost;Port=5432;Database=redline;Username=redline;Password=redline_dev"
```

```powershell
dotnet run --project src/Redline.Api --no-launch-profile --urls http://localhost:5299 -- --record artifacts/answers
```

```powershell
cd web; npm install; node scripts/online.mjs; node scripts/serve-online.mjs
```

Then open http://localhost:4173/redline/. To publish it somewhere else, set `SITE_URL` to the new address before the last command.
