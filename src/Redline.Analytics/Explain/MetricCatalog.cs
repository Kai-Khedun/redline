namespace Redline.Analytics.Explain;

/// <summary>What an ⓘ drawer shows for one metric: formula, citation, and what the number does NOT mean.</summary>
/// <param name="Key">Stable key used by the API and UI.</param>
/// <param name="Name">UI name.</param>
/// <param name="Formula">The formula in plain text.</param>
/// <param name="Citation">Primary source(s).</param>
/// <param name="WhatItDoesNotMean">The "what this doesn't mean" line every flag drawer ends with (brief §5.10).</param>
public sealed record MetricInfo(string Key, string Name, string Formula, string Citation, string WhatItDoesNotMean);

/// <summary>The explain text for every metric, kept next to the maths so the two can't drift apart.</summary>
public static class MetricCatalog
{
    /// <summary>Session-RPE load.</summary>
    public static readonly MetricInfo SrpeLoad = new("srpe-load", "Session load (sRPE)",
        "RPE (CR-10, ~30 min after the session) × duration (min) = load in AU. Daily load = sum of the day's sessions; a rest day is 0.",
        "Foster et al. 2001, J Strength Cond Res 15(1):109–115",
        "It is how hard the session felt to the player, not a measure of damage or fitness.");

    /// <summary>Acute vs chronic load (EWMA).</summary>
    public static readonly MetricInfo AcwrEwma = new("acwr-ewma", "Acute vs chronic load (EWMA)",
        "EWMA_today = load × λ + (1 − λ) × EWMA_yesterday, λ = 2/(N+1); acute N = 7, chronic N = 28; ratio = acute / chronic. Shown after 28 days of history.",
        "Williams et al. 2017, Br J Sports Med 51:209–210; bands from Gabbett 2016, Br J Sports Med 50:273–280; critique: Impellizzeri et al. 2020, J Athl Train 55(9):893–901",
        "This is not an injury prediction. The ratio is contested and the AIS advises against using it as an injury-risk indicator; it shows how recent load compares with what the player is used to.");

    /// <summary>Acute vs chronic load (uncoupled rolling).</summary>
    public static readonly MetricInfo AcwrUncoupled = new("acwr-uncoupled", "Acute vs chronic load (uncoupled rolling)",
        "Last-7-day load / mean weekly load of weeks 2–4 before today. A coupled 4-week ratio would read 4U / (U + 3), so thresholds don't transfer between methods.",
        "Lolli et al. 2019, Br J Sports Med 53:921–922; Windt & Gabbett 2019, Br J Sports Med 53:988–990",
        "This is not an injury prediction, and it has no 'safe' band: a 1.5 here is not the same number as a 1.5 on the EWMA view.");

    /// <summary>Week-on-week change.</summary>
    public static readonly MetricInfo WeekChange = new("week-change", "Week-on-week load change",
        "(load of the last 7 days − load of the 7 days before) / load of the 7 days before × 100.",
        "Gabbett 2016, Br J Sports Med 50:273–280",
        "A big rise is a reason to look at the plan, not proof that the week was too hard.");

    /// <summary>Monotony and strain.</summary>
    public static readonly MetricInfo Monotony = new("monotony", "Monotony and strain",
        "Over the last 7 days (rest days = 0): monotony = mean / SD of daily load; strain = weekly load × monotony. 'n/a' when all days are identical.",
        "Foster 1998, Med Sci Sports Exerc 30(7):1164–1168; the 2.0 cut-off is a practitioner heuristic, not from Foster",
        "High monotony means little variation between hard and easy days; it is not a diagnosis of overtraining.");

    /// <summary>Wellness z-score.</summary>
    public static readonly MetricInfo WellnessZ = new("wellness-z", "Wellness vs usual",
        "Per item: z = (today − mean of the previous 28 days) / max(SD, 0.3); needs 14 entries. Wellness z = mean of the five item z-scores. Negative = worse than usual.",
        "McLean et al. 2010, IJSPP 5(3):367–383; Flatt et al. 2018, Sports 6(3):93",
        "It compares the player with their own usual answers. It is self-reported and says nothing about why they feel this way.");

    /// <summary>HRV trend.</summary>
    public static readonly MetricInfo HrvTrend = new("hrv-trend", "HRV 7-day trend vs normal band",
        "7-day mean lnRMSSD (≥ 3 values) vs a band of 60-day mean × (1 ± SWC%), SWC% = 0.5 × CV60.",
        "AIS HRV Best Practice Guidelines 2023; Plews et al.; Buchheit 2014, Front Physiol 5:73",
        "A value outside the band is a change worth a conversation, not a diagnosis. Higher is not automatically better, and HRV alone doesn't tell you someone is stressed.");

    /// <summary>CMJ change.</summary>
    public static readonly MetricInfo CmjChange = new("cmj-change", "Jump (CMJ) vs usual",
        "Latest jump height vs the mean of the previous 6 tests. Changes smaller than the typical error (TE) are 'within noise'; SWC = 0.3 × within-athlete SD.",
        "Hopkins 2004, Sportscience 8:1–7; Claudino et al. 2017, J Sci Med Sport 20:397–402; McMahon et al. 2018, Sports 6(3):81",
        "A small drop can be noise or a bad day. It is not an injury warning.");

    /// <summary>Readiness status.</summary>
    public static readonly MetricInfo ReadinessStatus = new("readiness-status", "Readiness status",
        "Ready: all domains within ±1 SD / HRV inside its band. Caution: one domain beyond 1 SD in the bad direction (or HRV below its band). Flag: one domain beyond 2 SD, or caution on ≥ 2 domains. Insufficient data: ≥ 2 domains unavailable. HRV above its band adds a 'check context' note and load adds a badge; neither changes the status.",
        "Research-informed demo rule (Robertson et al. 2017 on traffic-light systems; Rebelo et al. 2026 on SD thresholds)",
        "Flag means 'talk to the player', never 'do not train'. No decision is made automatically.");

    /// <summary>Readiness Index.</summary>
    public static readonly MetricInfo ReadinessIndex = new("readiness-index", "Readiness Index",
        "100 − Σ weight × min(bad-direction deviation, 3). Weights: wellness 10 (SD), HRV 10 (SWC below the band; 0 inside it), CMJ 8 (SD; 0 within noise), load context 6 (number of active load flags).",
        "Redline demo rule (configurable)",
        "It is a summary of today's signals, not a prediction.");

    /// <summary>High-speed running distance.</summary>
    public static readonly MetricInfo HsrDistance = new("hsr-distance", "High-speed running (HSR)",
        "Distance in efforts above 19.8 km/h (5.5 m/s) lasting ≥ 0.5 s, excluding sprint distance (so HSR + sprint = all distance above 19.8 km/h). Positions are smoothed before speed is derived; speeds above 12 m/s are rejected.",
        "Gualtieri et al. 2023 (thresholds, PMC9968809); Allen et al. 2024 (dwell times)",
        "More HSR is not better or worse on its own: it depends on the session's purpose and the player's position.");

    /// <summary>Sprint distance.</summary>
    public static readonly MetricInfo SprintDistance = new("sprint-distance", "Sprint distance",
        "Distance in efforts above 25.2 km/h (7.0 m/s) lasting ≥ 1 s.",
        "Gualtieri et al. 2023; Allen et al. 2024",
        "Sprint distance depends on match situations; a low number is not a sign of low effort.");

    /// <summary>Accelerations and decelerations.</summary>
    public static readonly MetricInfo AccelDecel = new("accel-decel", "High-intensity accelerations / decelerations",
        "Efforts above +3 m/s² (accelerations) or below −3 m/s² (decelerations) lasting ≥ 0.5 s, from the smoothed speed.",
        "Harper, Carling & Kiely 2019, Sports Med 49:1923–1947",
        "Counts depend on sample rate and minimum effort duration, so compare only sessions measured the same way.");

    /// <summary>Peak speed as a share of maximal sprint speed.</summary>
    public static readonly MetricInfo MaxSpeedPctMss = new("max-speed-pct-mss", "Peak speed (% of max sprint speed)",
        "Highest smoothed speed in the session ÷ the player's tested maximal sprint speed × 100.",
        "Gualtieri et al. 2023 (individualised zones, ≥ 90% MSS)",
        "Not reaching high % MSS in a session is normal; it only matters when exposure is planned, e.g. in return to play.");

    /// <summary>RTP jump check.</summary>
    public static readonly MetricInfo RtpCmjPct = new("rtp-cmj-pct", "Jump vs pre-injury (return to play)",
        "Latest CMJ height ÷ mean of the last 4 tests before the injury × 100. Staff-set target, e.g. ≥ 95%.",
        "Taberner et al. 2019 (control → chaos); Ardern et al. 2016 (return-to-sport continuum)",
        "Meeting a criterion doesn't clear a player: moving to full performance is a shared decision by the physio and the head of performance.");

    /// <summary>Youth growth velocity.</summary>
    public static readonly MetricInfo GrowthVelocity = new("growth-velocity", "Growth velocity",
        "(latest height − an earlier height at least 60 days before) ÷ years between them, in cm/yr. A note is added above 7.2 cm/yr.",
        "Monasterio et al. 2024, Biol Sport 41(1) (PMC10765440)",
        "Fast growth is a reason to talk about load around the growth spurt. It is not a diagnosis or a prediction.");

    /// <summary>All entries.</summary>
    public static IReadOnlyList<MetricInfo> All { get; } =
        [SrpeLoad, AcwrEwma, AcwrUncoupled, WeekChange, Monotony, WellnessZ, HrvTrend, CmjChange, ReadinessStatus, ReadinessIndex,
         HsrDistance, SprintDistance, AccelDecel, MaxSpeedPctMss, RtpCmjPct, GrowthVelocity];
}
