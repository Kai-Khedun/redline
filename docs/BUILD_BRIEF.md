# REDLINE — Athlete Intelligence Platform
### Build brief

> **Tagline:** *Know who's on the edge, before they go over it.*
> A sport-science command centre that onboards athletes, tracks every metre they run, and explains, in plain language and real maths, who is ready, who is fatigued, and why.

**Alternative names** if "Redline" doesn't land: `HALO`, `KINETIQ`, `PULSEGRID`. Do a find-and-replace on `Redline` / `REDLINE` / `redline`.

---

## 0. How to use this document (read first)

1. Read this whole file, then `docs/research/sport-science-notes.md` (the science reference).
2. Build in the **phases in §12**, in order. Do not start a phase until the previous phase's Definition of Done passes.
3. After every phase, review the work against the science and these rules, and fix anything serious before moving on.
4. When something in this brief conflicts with the research notes on a *scientific* point, the research notes win. On a *product/design* point, this brief wins.
5. Never fake science. If a number is shown, it must come from a documented formula in `Redline.Analytics` with a unit test. If there isn't enough data, show an honest "insufficient history" state, never a made-up value.

---

## 1. The pitch

Most athlete-monitoring tools look like a spreadsheet wearing a dark theme. Redline is built to be the opposite:

- **Cinematic but honest.** Every glow, pulse and colour means something, and every flag can be clicked open to show the exact numbers and formula behind it ("Explainable Readiness").
- **Onboarding that feels like signing for a club.** Athletes go through a slick, mobile-first onboarding (consent → profile → baseline tests → device pairing) that ends with their **Athlete Card** being "minted" from their real baseline data.
- **A live pitch you can't stop watching.** Real (open) tracking data replayed over SignalR onto a 3D/2D pitch: speed-coloured trails, sprint "lightning", live-updating distance/HSR/sprint meters per player, all computed from raw positions in real time.
- **A What-If Week Planner.** Drag next week's sessions onto a calendar and watch projected acute/chronic load, ACWR, monotony and strain redraw live. It's a transparent, explainable take on the "future risk simulation" that the big vendors sell as a black box.

### The three "wow" moments (the demo must nail these)
1. **The Pulse** (live replay): the camera sweeps onto the pitch, the players come alive, and a sprint triggers a lightning trail plus a meter spike.
2. **The Card Mint** (onboarding finale): baseline tests animate into a holographic Athlete Card with a physical-qualities radar.
3. **The Why** (explainable readiness): click a red-flagged player, and the readiness score breaks down into a waterfall showing which component dragged it down (e.g. sleep z = −2.1, HRV 7-day average below his normal band, acute:chronic load 1.62 (EWMA)).

---

## 2. Users & roles (permission-based views)

| Role | Sees | Can do |
|---|---|---|
| **Head of Performance** (default demo role) | Everything | Configure thresholds, plan weeks, manage onboarding |
| **Coach** | Readiness status, availability, load, planner | Plan sessions. **Cannot** see medical notes or raw wellness answers (only the composite status) |
| **Physio / Medical** | Everything + injury notes + RTP | Manage injuries and the RTP board |
| **Athlete** | Only their own data | Daily check-in, post-session RPE, view own trends and card |

Ship a **demo role switcher** (top-right avatar menu) so the presenter can flip roles live and show health data disappearing for the Coach. This demonstrates privacy-by-design (POPIA, §14) and is a strong demo moment. Real auth (ASP.NET Core Identity + JWT) is Phase 6. Until then, use the role switcher with a `X-Demo-Role` header enforced server-side, so the API is genuinely role-filtered and it's not just hidden in the UI.

---

## 3. The demo world & storylines

Fictional club: **Durban Breakers FC** (men's first team, football/soccer). 25 players, a 20-week in-season block, matches on Saturdays plus 3 midweek fixtures (congested weeks matter for the story). Synthetic data is deterministic (fixed seed) so the demo looks identical every time.

Build these **four storylines** into the seed data. They are the demo script:

| # | Player (fictional) | Story | What the app shows |
|---|---|---|---|
| 1 | **Sipho Ndlovu**, CM | Was benched for 5 weeks, then thrown into a congested 3-games-in-7-days week | Acute load spikes over chronic → ACWR well above 1.5, monotony up, Today's Brief flags him. Planner shows how to rebuild him safely |
| 2 | **Liam Petersen**, RB | Hamstring strain in week 9, now in return-to-play | RTP board stage progression, chronic load rebuilding curve, max-speed exposure as % of his baseline max |
| 3 | **Thabo Mkhize**, ST | Normal training load, but bad sleep + stress (exams / new baby, keep it vague) | Wellness z-scores and HRV dip while load looks fine. This proves why wellness matters beyond GPS |
| 4 | **Kayden Moodley**, W (17-year-old academy call-up) | Joins mid-season, onboarding in progress. Under 18, so **guardian consent** is required (POPIA) | Guardian-consent gate in onboarding, onboarding tracker, "building baseline" states (e.g. "Acute vs chronic load unlocks in 16 days"), growth tracker, Data Trust panel |

Everyone else gets realistic, mostly green data with natural noise and the odd amber.

---

## 4. Feature spec (modules)

Each module lists **must-haves** (MVP) and **acceptance criteria** (AC).

### 4.1 Squad Command Centre (home, `/`)
- **Readiness Constellation:** all players as glowing orbs placed in formation on a dark pitch silhouette. Orb colour = readiness status (Ready / Caution / Flag / Insufficient data). Outer ring thickness = acute load. Flagged orbs pulse slowly. Hover → mini card; click → Player 360.
- **KPI strip** (count-up animation): Availability %, Players flagged, Squad acute load vs chronic, Check-in compliance today, Days to next match.
- **Today's Brief:** an auto-generated, plain-English summary of what changed overnight, built from deterministic templates over the flags (no LLM needed). Example: *"3 players need a look. Sipho Ndlovu: acute load is 1.6× his chronic after the midweek fixture, and monotony is high. Thabo Mkhize: sleep and stress well below his normal for 3 days, HRV below his normal range."* Sorted by severity.
- **Microcycle strip:** the current week as MD−4 … MD+1 tiles with planned vs actual load.

**AC:** Loads in < 1.5 s with the seeded data. Every number on screen links to its source view. Flags shown here match exactly the flags in Player 360.

### 4.2 Player 360 (`/players/:id`)
- **Header:** Athlete Card (mini), position, status, availability, **Readiness Index with an explainable waterfall** (§5.6).
- **Load tab:** daily sRPE bars + acute & chronic EWMA lines (the hero); ratio readout with **method toggle** (EWMA ⇄ uncoupled rolling) and neutral context bands (§5.2); week-on-week % change; monotony & strain per week; GPS session table (total distance, HSR, sprint distance, accels/decels, max speed, % of personal max speed, sample rate).
- **Wellness tab:** calendar heatmap of each wellness item as a z-score vs the athlete's own baseline; HRV lnRMSSD 7-day rolling average with normal band.
- **Neuromuscular tab:** CMJ height & RSI-modified trend vs baseline with smallest-worthwhile-change band.
- **Medical tab** (Physio/HoP only): injury history, body map, RTP status.
- **Growth tab** (under-18s only): height velocity curve with a note when growth is rapid (fast growth around peak height velocity is linked to growth-related injuries). Never shown on public/squad leaderboards.
- **Info chips:** every chart has an ⓘ that opens a drawer with the formula, the citation, and "what this does NOT mean".

**AC:** Coach role gets a 403 from the API for the medical tab and for raw wellness answers. The waterfall components add up exactly to the index.

### 4.3 The Pulse: live session/match replay (`/pulse/:sessionId`)
- **3D pitch** (react-three-fiber): pitch floating in a dark void, glowing line markings, players as capsules/discs with team colours and shirt numbers, ball as a bright point. Speed-coloured fading trails (cool → hot by speed zone). Camera intro fly-in, then orbit controls; toggle to **2D tactical top-down**.
- **Sprint lightning:** when a player crosses the sprint threshold, their trail turns electric and a short flash plays. Optional subtle sound.
- **Live meters panel:** per player distance, HSR distance, sprint distance, accel/decel counts and current speed, computed live from positions (§5.4). Sort by any column, then click a player to follow-cam.
- **Overlays:** team convex hull / compactness, heatmap layer, distance-to-nearest-opponent.
- **Scrubber:** play/pause, 1×/4×/16×, jump to events.
- **Streaming:** the backend replays frames over **SignalR** at 10 Hz. The frontend interpolates for smooth 60 fps.
- **Data source:** **SkillCorner open data** (MIT licence, 10 fps broadcast tracking, A-League matches) is the primary source because its licence is clean and 10 fps matches the stream rate. Broadcast tracking has players off-camera at times: the files are `{matchId}_tracking_extrapolated.jsonl` and each player entry carries an `is_detected` flag. Render extrapolated players (`is_detected = false`) faded and show their meter values as "estimated". **Metrica Sports sample data** (25 Hz, CSV, no formal licence, asks for acknowledgement) is the alternative importer. Credit the source in the footer.

**AC:** 22 players + ball at 60 fps on a mid-range laptop. Meter totals at the end of the replay match the post-session summary computed by the backend within ±1%.

### 4.4 What-If Week Planner (`/planner`)
- Drag session templates (e.g. *MD−4 Strength/Small-sided*, *MD−3 High-intensity*, *MD−2 Tactical*, *MD−1 Activation*, *Match*, *Recovery*, *Off*) onto the next 7 days, per squad or per player. Each template has an expected sRPE load and GPS profile, which can be edited.
- **Projection panel** redraws live: projected acute & chronic EWMA, ACWR (both EWMA and uncoupled rolling, §5.2), weekly monotony and strain. Players whose projections leave the context bands are highlighted.
- "Apply suggestion" for flagged players proposes a lighter template on the spike day. This is a deterministic rule, and the UI always shows why.

**AC:** Projection maths is the same engine as historical maths (same C# code path, called via `/api/planner/project`). Unit tests cover the projections.

### 4.5 Onboarding

**Staff onboarding (`/setup`):**
1. Create club → squad → sport (football default, rugby as option)
2. **Roster import:** drag-drop CSV with column-mapping preview and validation errors shown inline
3. **Thresholds:** speed zones absolute (default) or individualised (% of each athlete's max speed); accel threshold; readiness rule weights
4. Invite athletes: per-athlete magic link + QR code (demo: links work locally without email)
5. **Onboarding tracker:** table showing each athlete's progress through the steps below, with what's missing

**Athlete onboarding (`/join/:token`, mobile-first, the cinematic one):**
1. **Welcome:** club crest, "You've been called up."
2. **Consent (POPIA):** a plain-language privacy notice covering what POPIA s18 requires (what's collected, who sees it, why, what's optional, what happens if you say no, where it's hosted / cross-border, and your rights to access, correct, object and complain to the Information Regulator). Then granular toggles: (a) GPS & performance data, (b) health & medical, (c) HRV & wellness, (d) sharing with external parties (national team, agents), (e) research use. Each has a "what this means" expander. Consent is versioned and timestamped, and can be withdrawn later from settings. Show **"Your choices here will not affect selection"**, because clubs are employers and consent must be genuinely voluntary.
   - **Under 18 → guardian gate:** a parent/guardian (POPIA "competent person") must give consent via their own link before any health/wellness data is collected. The athlete sees a friendly "waiting for your guardian" state.
3. **Profile:** position, DOB, dominant foot, height, body mass
4. **Health screen:** simple yes/no questions + previous injuries via a clickable **body map**
5. **Baseline tests:** CMJ (height + RSImod), 10 m & 30 m sprint, max sprint speed, 30-15 IFT (or Yo-Yo IR1), resting HR, morning HRV. Each has a short "how to do this test" card (HRV: on waking, seated, 1–5 min). Allow "test scheduled" as a state. Explain that "the first 2–4 weeks build your personal baseline". Under-18s also record height for the **growth tracker** (re-measure every 3–4 months).
6. **Device pairing:** pair a (simulated) GPS vest by serial/QR
7. **Daily check-in setup:** preferred reminder time
8. **Card Mint:** baselines animate into a holographic **Athlete Card**: overall + 6 physical qualities (Speed, Acceleration, Repeat-Sprint, Aerobic, Power, Robustness) as a radar, all derived from baseline tests via documented percentile mappings. Original design only, don't imitate any video-game card.

**AC:** Onboarding works fully on a 390 px-wide viewport. Consent records are stored with version + timestamp, and withdrawing health consent hides that athlete's wellness/HRV from all staff views immediately.

### 4.6 Athlete app (`/me`, PWA, mobile-first)
- **30-second morning check-in:** 5 wellness sliders (§5.3) + optional HRV entry. Big thumb-friendly controls, haptic-feel animations, streak counter.
- **Post-session RPE:** CR-10 scale with verbal anchors, auto-filled duration from the session.
- **My week:** own load, wellness trend, and a friendly summary. No squad comparisons, no other players' data.
- **My privacy (Consent Centre):** a visual map of which staff roles can see which of my data (e.g. Coach sees status only, Physio sees medical), with revocable toggles and the consent history.

### 4.7 Return-to-Play board (`/rtp`, Physio/HoP)
- Kanban based on the return-to-sport continuum (Ardern et al. 2016) and the "control → chaos" running progression (Taberner et al. 2019): *Injured → Rehab (control) → Return to participation (modified training) → Return to sport (full training) → Return to performance (match fit)*
- Each card shows criteria checks with live values, e.g. "Max speed ≥ 90% of baseline MSS: 92% ✅", "CMJ ≥ 95% of baseline: 91% ❌", "Chronic load ≥ 80% of pre-injury: 74% ❌", "HSR exposure ≥ 85% of his match demand: 88% ✅". GPS targets are a % of the player's **own** pre-injury demands. Criteria are configurable and labelled *staff-set criteria*. Moving to "Return to performance" requires a **shared sign-off** (physio + head of performance), never automatic.

### 4.8 Data Trust panel (`/data-trust`)
- Per athlete: check-in compliance (last 28 days), GPS dropouts/low-quality sessions, days of history available, which metrics are currently suppressed for insufficient data.
- Squad-level data quality score. Bad data creates false flags, so make this visible.

### 4.9 Weekly report (`/reports/weekly`)
- Print-friendly page (and PDF via browser print) summarising the week: availability, flags, load per player, wellness compliance, RTP progress.

---

## 5. The science engine (`Redline.Analytics`)

A **pure C# class library**: no EF, no HTTP, no `DateTime.Now`. It takes data in and returns results out, so it's 100% unit-testable. Every public method has an XML doc comment with the **formula, units and citation**. The exact formulas, thresholds and references are in `docs/research/sport-science-notes.md`; implement from there. Summary:

### 5.1 Internal load
```text
sRPE_load (AU) = RPE (CR-10, collected ~30 min post-session) × duration_min      // Foster 2001
daily_load     = Σ sRPE_load for that day (rest day = 0, NOT missing)
weekly_load    = Σ daily_load over the last 7 calendar days
week_change_%  = (this 7d load − previous 7d load) / previous 7d load × 100      // coaches find this most intuitive
```
CR-10 anchors in the UI: 0 Rest · 1 Very, very easy · 3 Moderate · 5 Hard · 7 Very hard · 10 Maximal.

### 5.2 "Load Spike Indicator" (ACWR), done responsibly
Never call it "injury risk". The UI label is **"Acute vs chronic load"** with the ratio as a secondary readout.
```text
EWMA_today = Load_today × λ + (1 − λ) × EWMA_yesterday        // Williams et al. 2017
λ = 2 / (N + 1)  →  acute N=7: λ=0.25 · chronic N=28: λ≈0.0690
ACWR_EWMA = EWMA_acute / EWMA_chronic                          // DEFAULT

Uncoupled rolling (toggle):                                     // Lolli 2019; Windt & Gabbett 2019
ACWR_RA_uncoupled = acute_7d_load / mean(weekly loads of weeks 2–4 before today)
```
- **Seed** the EWMA with the mean of the first 7 (acute) / 28 (chronic) days. **Suppress** the display until ≥ 28 days of history. (Seeding method is an assumption; Williams 2017 full text is paywalled.)
- Always print the **method** next to the value. Never compare thresholds across methods (coupled = 4U/(U+3); a "1.5" isn't the same number in both).
- Chart: **two lines (acute & chronic EWMA) are the hero**, ratio underneath. Shade **0.8–1.3 as neutral "typical range"** (not green, not "safe"). Mark **> 1.5 as "rapid increase — review"** with a Gabbett 2016 tooltip and a "Why is this metric contested?" link (Impellizzeri 2020; the AIS advises against using ACWR as an injury-risk indicator).
- Grey it out when check-in compliance in the window is low.

### 5.3 Monotony & strain (Foster 1998)
```text
monotony = mean(daily_load[d−6..d]) / SD(daily_load[d−6..d])     // include 0s for rest days
strain   = weekly_load × monotony
SD = 0 → return "n/a", never Infinity/NaN
```
The common "monotony > 2.0" cut-off is a **practitioner heuristic** (not in Foster's papers). Make it a config value and label it that way.

### 5.4 Wellness (McLean-style, 5 items, 1–5, higher = better)
Items: **Fatigue, Sleep quality, Muscle soreness, Stress, Mood**, collected ~30 min before training or on waking.
```text
baseline_i = athlete's own values for item i over the previous 28 days, EXCLUDING today
require n ≥ 14 entries, else "building baseline (n/14)"
z_i        = (x_i,today − mean(baseline_i)) / max(SD(baseline_i), 0.3)     // SD floor stops "always answers 3" blowing up
wellness_z = mean(z_i)       // negative = worse than usual
```
Always show the **raw answer next to the z-score**. If you ever support a Hooper 1–7 (higher = worse) scale, flip the sign so negative always means worse.

### 5.5 HRV (AIS best-practice method)
```text
lnRMSSD_d = ln(RMSSD_d in ms)            // morning, seated, 1–5 min, validated device
roll7     = mean(lnRMSSD over last 7 days), needs ≥ 3 valid values
base60    = mean(lnRMSSD over last 60 days); CV60 = SD60 / base60 × 100
SWC%      = 0.5 × CV60
band      = [base60 × (1 − SWC%/100), base60 × (1 + SWC%/100)]
flag when roll7 is outside the band. Never flag on a single day.
```
Interpret alongside resting HR (↓HRV + ↑HR = accumulated fatigue pattern). **Higher HRV is not automatically better** (parasympathetic saturation), so values above the band show as "above normal range: check context", not green.

### 5.6 Neuromuscular (CMJ)
- Report **jump height + RSImod** (= jump height / time to take-off). Don't show both RSImod and FT:CT (r ≈ 0.94, redundant).
- Each test = mean of the best 2 of 3 trials (Claudino 2017). **Readiness baseline = mean of the athlete's previous 6 tests** (min 2, today excluded); RTP reference = mean of the last 3–4 pre-injury tests. Never "best 2–3 sessions of the season": that reference sits ~1.5 SD high and would flag most of the squad (corrected after the Phase 1 review). Change is "real" when |Δ| > SWC and clearly exceeds typical error (TE).
```text
TE  = SD(test2 − test1) / √2
SWC = 0.2 × between-athlete SD (squad level) or 0.3 × within-athlete variation (individual)
```
- **Signal vs noise rendering:** changes smaller than TE render faded and labelled "within noise". This teaches stats through design.

### 5.7 External load from tracking/GPS
| Metric | Default (config, not constant) | Notes |
|---|---|---|
| HSR | **> 19.8 km/h (5.5 m/s)**, min dwell 0.5 s | UEFA/FIFA use 20 km/h |
| Sprint | **> 25.2 km/h (7.0 m/s)**, min dwell 1 s | Option: ≥ 90% of athlete's max sprint speed (individualised) |
| High-intensity accel / decel | **> +3 m/s² / < −3 m/s²**, min duration 0.5 s | Expect more decels than accels in football |
| Intensity | distance per minute (m/min) | |
| Max speed | peak smoothed speed, also as **% of personal MSS** | |
| Metabolic power | optional, labelled **"estimated"** | Osgnach 2010; verify equations before use |

Engineering rules:
- **Smooth positions before differentiating** (e.g. Savitzky–Golay or a low-pass Butterworth filter) or speed/accel will be pure noise. Reject physically impossible speeds (> 12 m/s) as tracking errors.
- Store **sample rate** and **min-effort duration** with every session, because both change the numbers.
- PlayerLoad is accelerometer-based (100 Hz IMU) and Catapult-specific. It can't be computed from positional data, so don't fake it from x/y. Leave it as a nullable column for imported vendor data.

### 5.8 Readiness status (RAG) + Readiness Index waterfall
Status is the primary signal (research-informed demo rule, configurable):
```text
domains: Wellness (wellness_z), HRV (roll7 vs band, expressed in SWC units), CMJ (Δ vs baseline in SD/SWC units)
GREEN  : all domains within ±1 SD / inside band
AMBER  : one domain beyond 1 SD in the bad direction (or HRV outside band)
RED    : one domain beyond 2 SD bad direction, OR amber on ≥ 2 domains the same day
GREY   : insufficient data for ≥ 2 domains
Load context (EWMA ACWR > 1.5, week_change > config %, monotony > config) adds a "load" badge and reason, but doesn't change RAG on its own.
```
**RED means "talk to the player", never "do not train".** No automatic decisions in UI copy.

**Readiness Index (0–100)** is a visual *summary of today's flags*, labelled exactly that ("summary of today's signals, not a prediction"):
```text
index = 100 − Σ penalty_k
penalty_k = weight_k × clamp(bad_direction_deviation_k, 0, 3)     // deviation in SD units
default weights: wellness 10, HRV 10, CMJ 8, load context 6       // config, shown in settings
```
The **waterfall** shows 100 → each penalty → final index, with the raw values, baseline, threshold and citation per bar. The bars must sum exactly.

### 5.9 Minimum history (show a designed "building baseline" state until met)
| Metric | Needs |
|---|---|
| Chronic EWMA / ACWR | ≥ 28 days |
| Wellness z | ≥ 14 entries in the last 28 days |
| HRV band | ≥ 3 values in last 7 days for roll7; ≥ 28 values toward the 60-day baseline (show "provisional" until 60) |
| CMJ change | baseline from ≥ 2 sessions |
| Monotony | 7 consecutive days of load records (rest = 0 counts) |

### 5.10 Plain-language wording (Buchheit-style)
Use magnitude words, not false precision: *"possible small decrease in CMJ"*, *"sleep well below his normal for 3 days"*, *"load rose 38% week-on-week"*. Every flag drawer ends with a **"What this doesn't mean"** line (e.g. "This is not an injury prediction").

---

## 6. Data model (EF Core, PostgreSQL)

```
Club(Id, Name, Crest, Sport)
Squad(Id, ClubId, Name, Season)
Athlete(Id, SquadId, FirstName, LastName, Position, DateOfBirth, DominantFoot, HeightCm, MassKg, ShirtNumber, Status, IsSynthetic)
Guardian(Id, AthleteId, Name, Email, Relationship)                                       -- required when athlete < 18
ConsentRecord(Id, AthleteId, ConsentType, Granted, Version, TimestampUtc, GivenBy[Self|Guardian], GuardianId?)   -- append-only
GrowthMeasurement(Id, AthleteId, Date, StandingHeightCm)                                  -- youth growth tracker
OnboardingProgress(AthleteId, Step, State, UpdatedUtc)
Device(Id, Serial, Type, AthleteId?, PairedUtc)
BaselineTest(Id, AthleteId, TestType, Value, Unit, TestedOn, Notes)                     -- CMJ, Sprint10, Sprint30, MaxSpeed, IFT, RestingHR
Session(Id, SquadId, Date, Type[Training|Match|Recovery], MatchDayCode[MD-4..MD+2], PlannedDurationMin, Opponent?)
SessionParticipation(Id, SessionId, AthleteId, DurationMin, Rpe, SrpeLoad)              -- SrpeLoad = Rpe x DurationMin
GpsSummary(Id, SessionId, AthleteId, TotalDistanceM, HsrDistanceM, SprintDistanceM, Accels, Decels, MaxSpeedMs, PlayerLoad?, SampleRateHz, MinEffortDurationS, DataQuality)
WellnessEntry(Id, AthleteId, Date, Fatigue, Sleep, Soreness, Stress, Mood, SleepHours?)
HrvReading(Id, AthleteId, Date, RmssdMs, LnRmssd, RestingHr)
CmjTest(Id, AthleteId, Date, JumpHeightCm, RsiMod?)                                       -- RSImod only; FT:CT is redundant
Injury(Id, AthleteId, DateOfInjury, BodyRegion, Type, Severity, Mechanism, ExpectedReturn?, Notes)  -- medical-only
RtpCase(Id, InjuryId, Stage, StageEnteredOn) + RtpCriterion(Id, RtpCaseId, Metric, Operator, Target, CurrentValue, Met)
ThresholdConfig(Id, SquadId, Key, Value)                                                 -- speed zones, accel threshold, readiness weights
PlannedSession(Id, SquadId, AthleteId?, Date, TemplateKey, ExpectedSrpe, ExpectedHsrM)
TrackingDataset(Id, SessionId, Source, FilePath, FrameRateHz, PitchLengthM, PitchWidthM)  -- frames live in files, not rows
AuditLog(Id, Actor, Role, Action, Entity, EntityId, TimestampUtc)                          -- who viewed/changed health data
```

Computed metrics (daily loads, EWMA, ACWR, z-scores, flags) are **computed on read** by `Redline.Analytics` and cached in memory. Don't store derived values as source of truth.

---

## 7. Synthetic data generator (`Redline.Seeder`)

The data has to *feel* real. Hand-random noise looks fake within seconds, so drive everything from a simple physiological model:

1. **Fitness-fatigue (Banister impulse-response) model** per player: each day's training load adds to a slow "fitness" component (time constant ≈ 42 days) and a fast "fatigue" component (≈ 7 days). Use the latent fatigue to drive wellness, HRV and CMJ, so they move *together* in a believable way after hard weeks and matches.
2. **Microcycle structure:** sRPE and GPS by match-day code (MD−4 high volume, MD−3 high intensity, MD−2 moderate, MD−1 low, Match highest, MD+1 recovery/off). Starters vs bench players differ (bench players get "top-up" sessions, which is realistic).
3. **Positional GPS profiles:** sample match values from these priors (mean ± SD per 90 min; derived from Baptista 2019, Mallo 2015 and Gualtieri 2023, with GK and accel rows estimated) and add player-level multipliers + day-to-day noise:

   | Pos | Total dist (m) | HSR 19.8–25.2 (m) | Sprint > 25.2 (m) | Peak (km/h) | Accels > 3 m/s² | Decels < −3 m/s² |
   |---|---|---|---|---|---|---|
   | GK | 5,500 ± 500 | 60 ± 30 | 5 ± 5 | 24 ± 1.5 | 3 ± 2 | 3 ± 2 |
   | CB | 10,000 ± 600 | 400 ± 100 | 120 ± 60 | 30.5 ± 1.0 | 10 ± 4 | 14 ± 5 |
   | FB | 10,700 ± 600 | 650 ± 150 | 280 ± 100 | 32.0 ± 1.0 | 14 ± 5 | 18 ± 6 |
   | CM | 11,500 ± 700 | 550 ± 130 | 140 ± 70 | 30.5 ± 1.0 | 11 ± 4 | 15 ± 5 |
   | W | 11,100 ± 700 | 700 ± 150 | 320 ± 110 | 32.5 ± 1.0 | 15 ± 5 | 19 ± 6 |
   | FW | 10,600 ± 600 | 650 ± 150 | 290 ± 110 | 32.0 ± 1.0 | 14 ± 5 | 17 ± 6 |

   Training days are a % of match demand by match-day code. **These % are an assumption (not sourced); keep them in config and tune them:** MD−4 ≈ 65% TD / 40% HSR / 30% sprint; MD−3 ≈ 75% / 70% / 60%; MD−2 ≈ 50% / 30% / 20%; MD−1 ≈ 35% / 15% / 15%; MD+1 recovery ≈ 30% / 5% / 0% for starters, with a "top-up" session for unused subs.
4. **Wellness:** 5 items on 1–5 (higher = better) = individual baseline + fatigue effect + life-stress events + noise, clamped and rounded. Give a couple of players a "always answers 3" habit to exercise the SD floor. ~85–92% compliance with realistic gaps (weekends lower). *Optional:* calibrate autocorrelation, sRPE ranges and compliance gaps against **SoccerMon** (CC BY 4.0, real elite wellness + GPS) using only its small subjective-report files.
5. **HRV:** individual baseline lnRMSSD (≈ 3.8–4.6) minus a fatigue effect plus noise; disturbed in Thabo's storyline.
6. **CMJ:** weekly test on MD−2 or MD+2; dips 24–48 h after matches proportional to fatigue.
7. **Storylines (§3)** are injected as explicit overrides on top of the model.
8. **Tracking for The Pulse:** import **SkillCorner open data** (MIT, 10 fps JSONL) via an importer that converts it to a normalised frame format (`t, playerId, x_m, y_m, isDetected`, ball). Metrica (25 Hz CSV, coordinates normalised 0–1 on 105 × 68 m) is a second importer behind the same interface. In the replay, players wear Durban Breakers names, but the UI labels the session **"Replay: open tracking data (SkillCorner), player names fictional"**, and the footer + README credit the source. Don't present real players' data as the demo squad's season data: the season data is fully synthetic, and only the replay uses open tracking.
9. **Label synthetic data as synthetic** (`IsSynthetic` flag, a subtle "Demo data" badge in the top bar).

Seed is deterministic: `dotnet run --project src/Redline.Seeder -- --seed 2026 --weeks 20`.

---

## 8. API surface (ASP.NET Core minimal APIs, grouped)

```
GET  /api/squad/overview                    -> constellation, KPIs, today's brief
GET  /api/athletes/{id}/summary             -> header + readiness waterfall
GET  /api/athletes/{id}/load?from&to        -> daily loads, EWMA, ACWR (both), monotony, strain
GET  /api/athletes/{id}/wellness?from&to    -> raw (role-gated) + z-scores
GET  /api/athletes/{id}/hrv?from&to
GET  /api/athletes/{id}/cmj
GET  /api/athletes/{id}/medical             -> Physio/HoP only
POST /api/checkins/wellness                 -> athlete
POST /api/checkins/rpe                      -> athlete
GET  /api/sessions/{id}/gps
POST /api/planner/project                   -> body: planned sessions; returns projections + flags
GET  /api/rtp                               -> board
PATCH /api/rtp/{caseId}/stage
POST /api/onboarding/invite                 -> magic link + QR
POST /api/onboarding/{token}/consent | profile | health | baselines | device
POST /api/roster/import                     -> CSV, returns validation report
GET  /api/data-trust
GET  /api/reports/weekly?week=
HUB  /hubs/pulse                            -> JoinSession(sessionId), Play/Pause/Seek/Speed; server pushes Frame batches
```

OpenAPI + Scalar UI enabled in Development. Use ProblemDetails for errors and FluentValidation for input.

---

## 9. Design system — "Night Stadium"

**Mood:** a stadium at night seen from the analyst's box. Deep, near-black space; light is information. One signature colour, used sparingly.

| Token | Value | Use |
|---|---|---|
| `--bg` | `#07090B` | App background |
| `--surface` | `#0E1216` | Cards/panels |
| `--raised` | `#151A20` | Hover, popovers |
| `--line` | `#232A33` | Borders, gridlines |
| `--text` | `#E8EDF2` | Primary text |
| `--muted` | `#8A96A3` | Secondary text |
| `--volt` | `#D4FF3A` | **Brand accent**: primary actions, focus, selected states, the "Redline" wordmark. Use sparingly |
| `--tracking` | `#3DD9FF` | Tracking/live data, info |
| `--ready` | `#3DDC97` | Status: ready |
| `--caution` | `#FFB020` | Status: caution |
| `--flag` | `#FF4D4F` | Status: flag |
| `--nodata` | `#5B6673` | Status: insufficient data (never green by default) |

- **Type:** Display `Big Shoulders Display` (condensed, stadium-signage energy) for big numbers and headers. UI text `Geist`. Numbers `Geist Mono` with `font-variant-numeric: tabular-nums` so numbers don't jitter while counting.
- **Status is never colour-only:** pair with an icon/shape (● ready, ▲ caution, ◆ flag, ○ no data) and a text label. Colour-blind safe.
- **Motion with meaning:** count-ups on load, staggered reveals, flags pulse, and nothing else moves without a reason. Respect `prefers-reduced-motion` (no fly-ins, no pulses).
- **Charts:** custom with visx/d3. No default chart-library look, thin 1 px gridlines in `--line`, direct labels instead of legends where possible, context bands as soft fills.
- **Texture:** subtle noise overlay + faint pitch-line motifs in empty states. Glows only on data (orbs, trails), not on chrome.
- **Layout:** left rail nav (icons + labels), top bar with squad switcher, date, role switcher. Dense but breathable: 8 px spacing grid.
- **Empty/insufficient states are designed:** e.g. a dimmed chart with "ACWR unlocks in 16 days. Chronic load needs 28 days of history."

---

## 10. Tech stack & architecture

**Backend (Kai's home turf, show it off):**
- **.NET 10 (LTS)**, ASP.NET Core minimal APIs, **SignalR** for The Pulse
- **EF Core** + **PostgreSQL** (Npgsql); migrations checked in
- Projects: `Redline.Domain` (entities), `Redline.Analytics` (pure maths), `Redline.Infrastructure` (EF, repositories, tracking file reader), `Redline.Api` (endpoints, hubs, auth/role policies), `Redline.Seeder`
- FluentValidation, Serilog, OpenAPI + Scalar, ProblemDetails, output caching for heavy reads

**Frontend:**
- **React 19 + Vite + TypeScript** (strict)
- **Tailwind CSS v4** with the tokens above as CSS variables
- **TanStack Query** (server state), **Zustand** (UI state), **React Router**
- **visx + d3-scale/d3-shape** for charts, **react-three-fiber + drei** for the 3D pitch, **Motion** (Framer Motion) for UI animation, **dnd-kit** for the planner, **@microsoft/signalr** client
- PWA via `vite-plugin-pwa` for `/me`

**Ops:**
- `docker-compose.yml`: postgres, api, web
- **GitHub Actions CI:** build, test (`dotnet test` + `vitest`), lint, type-check; Testcontainers for API integration tests
- Repo on Kai's **personal** GitHub (`Kai-Khedun`), not the school account

```
redline/
├─ docs/  BUILD_BRIEF.md · research/sport-science-notes.md · DEMO_SCRIPT.md
├─ src/  Redline.Domain · Redline.Analytics · Redline.Infrastructure · Redline.Api · Redline.Seeder
├─ tests/ Redline.Analytics.Tests · Redline.Api.Tests
├─ web/  (Vite app)
├─ data/ tracking/ (imported open tracking data, gitignored if large)
├─ docker-compose.yml
└─ .github/workflows/ci.yml
```

---

## 11. Code conventions

- Analytics code reads **top to bottom**: one method per metric, the formula in the doc comment, a citation, units in names (`SprintDistanceM`, `MaxSpeedMs`). Kai needs to be able to explain every line in a demo.
- No magic numbers: all thresholds come from `ThresholdConfig` with defaults defined in one `AnalyticsDefaults.cs` with citations.
- Dates are `DateOnly` for daily metrics; computations take an explicit "as of" date (never `DateTime.Now` inside analytics).
- Frontend: feature folders (`features/squad`, `features/player`, `features/pulse`, `features/planner`, `features/onboarding`, `features/athlete`, `features/rtp`), shared `ui/` primitives, generated API types from OpenAPI.

---

## 12. Build phases & Definition of Done

Review the science at the end of every phase.

| Phase | Scope | Definition of Done |
|---|---|---|
| **1. Foundations** | Solution + projects, docker-compose, EF model + migrations, Seeder (Banister model, microcycles, 25 players, 20 weeks, storylines), CI pipeline | `docker compose up` gives a seeded DB. CI green. Seeder output sanity report (per-position match averages printed and within the research ranges) |
| **2. Analytics engine** | All of §5 in `Redline.Analytics` + unit tests with hand-calculated fixtures (include a spreadsheet-style worked example in the test comments) | ≥ 95% line coverage on Analytics. Formulas reviewed against their sources |
| **3. API + Command Centre + Player 360** | Endpoints, role policies, design system, Squad Command Centre, Player 360 (all tabs), explainable waterfall, info drawers | Storylines 1, 3, 4 visible and correct. Coach role blocked from medical/raw wellness (integration tests) |
| **4. The Pulse** | Tracking importer, SignalR replay hub, 3D + 2D pitch, trails, sprint lightning, live meters, overlays | 60 fps, meter totals match backend within ±1% |
| **5. Onboarding + Athlete app + Planner + RTP** | Staff setup, roster import, athlete onboarding + Card Mint, `/me` PWA, What-If Planner, RTP board (storyline 2), Data Trust | Full athlete onboarding on mobile viewport. Planner projections tested |
| **6. Polish & ship** | Real auth (Identity + JWT), weekly report, reduced-motion pass, accessibility pass (axe), performance pass, `DEMO_SCRIPT.md`, README with screenshots/GIF, optional static demo build | Lighthouse ≥ 90 perf/a11y on main views. Demo script runs end to end in 3 minutes |

---

## 13. Testing

- **Analytics:** xUnit, table-driven tests, hand-calculated expected values (e.g. a 35-day load series with known EWMA/ACWR/monotony results). Edge cases: zero-load days, missing days, SD = 0 (monotony undefined → handle explicitly), fewer days than the minimum history.
- **API:** integration tests with Testcontainers Postgres, including role-based access tests.
- **Frontend:** vitest + Testing Library for logic and components, one Playwright smoke test per main route.
- **Seeder:** property tests that generated data stays within physiological ranges.

---

## 14. Guardrails (non-negotiable)

1. **No injury prediction claims.** Redline flags *context* ("load spiked", "below his normal") for humans to interpret. Never show "injury probability" or "X% risk". Every flag drawer includes a "What this doesn't mean" line.
2. **Individual baselines.** Z-scores and bands are computed per athlete vs their own history, never vs squad averages.
3. **Insufficient data is a state, not a zero.** Minimum history rules (see research notes) suppress metrics with a designed empty state.
4. **POPIA privacy by design:** health/wellness data is *special personal information* (s26). Explicit, granular, versioned, revocable consent. Guardian consent for under-18s (ss34–35). Medical notes visible only to staff with a duty of confidentiality (s32). Role-gated access enforced in the API. Audit log of every view/change of medical data. Data minimisation (collect only what's used). Consent withdrawal takes effect immediately. A hosting notice if data is stored outside South Africa (s72).
5. **Fictional people only.** All player names are fictional and the season data is synthetic. Open tracking data is credited: SkillCorner (MIT), Metrica (acknowledgement), SoccerMon (CC BY 4.0) if used.
6. **Explain, don't decide.** Suggestions in the planner are labelled as suggestions with the rule shown. RED means "talk to the player", never "do not train".
7. **Don't infer emotion/stress** from physiological data in copy (e.g. never "Thabo is stressed" from HRV alone). Report what was measured or self-reported.

---

## 15. Demo script (target: 3 minutes)

1. **Command Centre** (20 s): constellation glows in, KPIs count up, Today's Brief names Sipho, Thabo and Liam.
2. **The Why** (40 s): click Sipho → readiness waterfall → load tab shows the spike → ⓘ drawer explains EWMA ACWR and its limits (credibility moment).
3. **Wellness matters** (20 s): Thabo, green load and red wellness/HRV. "GPS alone would have missed this."
4. **What-If Planner** (30 s): drag a lighter MD−3 for Sipho → projections redraw back into range.
5. **The Pulse** (40 s): fly-in, play at 4×, sprint lightning, sort meters by sprint distance, follow-cam.
6. **Onboarding** (20 s): open Kayden's invite on a phone-sized viewport, consent, baselines, **Card Mint**.
7. **Privacy flip** (10 s): switch to Coach role, medical tab gone, API returns 403. "Privacy by design, POPIA-ready."

---

## 16. Stretch goals (after Phase 6)

- LLM "Ask Redline" over the athlete's computed metrics (answers must cite the metric values; no medical advice)
- Rugby mode (different positional profiles, collision counts)
- Video sync: link a sprint event to a timestamp in match video
- Export to CSV / integration webhooks
- Squad comparison views for academy talent ID (percentiles by age group)

---

*Product direction and decisions: Kai Khedun.*
