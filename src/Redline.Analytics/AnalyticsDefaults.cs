namespace Redline.Analytics;

/// <summary>
/// Default thresholds and windows for every Redline metric, in one place, with citations.
/// These are defaults only: each squad can override them through ThresholdConfig rows using <see cref="All"/> keys.
/// Source for every value: docs/research/sport-science-notes.md (section numbers given per constant).
/// </summary>
public static class AnalyticsDefaults
{
    // ---------------------------------------------------------------- External load (notes §5)

    /// <summary>Conversion factor: speed in km/h = speed in m/s × 3.6.</summary>
    public const double KmhPerMs = 3.6;

    /// <summary>High-speed running threshold, 19.8 km/h = 5.5 m/s (most common absolute value; Gualtieri et al. 2023). UEFA/FIFA use 20 km/h.</summary>
    public const double HsrThresholdMs = 5.5;

    /// <summary>Minimum dwell above the HSR threshold for an effort to count, 0.5 s (Allen et al. 2024, EPL TRACAB).</summary>
    public const double HsrMinDwellS = 0.5;

    /// <summary>Sprint threshold, 25.2 km/h = 7.0 m/s (Gualtieri et al. 2023; Allen et al. 2024). UEFA/FIFA use 25 km/h.</summary>
    public const double SprintThresholdMs = 7.0;

    /// <summary>Minimum dwell above the sprint threshold for an effort to count, 1 s (Allen et al. 2024).</summary>
    public const double SprintMinDwellS = 1.0;

    /// <summary>Individualised sprint option: share of the athlete's maximal sprint speed (≥ 90% MSS; Gualtieri et al. 2023).</summary>
    public const double IndividualSprintShareOfMss = 0.90;

    /// <summary>High-intensity acceleration threshold, +3 m/s² (used by 58% of studies; Harper, Carling &amp; Kiely 2019).</summary>
    public const double AccelThresholdMs2 = 3.0;

    /// <summary>High-intensity deceleration threshold, −3 m/s² (Harper, Carling &amp; Kiely 2019).</summary>
    public const double DecelThresholdMs2 = -3.0;

    /// <summary>Minimum duration of an acceleration/deceleration effort, 0.5 s (literature range 0.2–1 s; Harper et al. 2019).</summary>
    public const double AccelMinDurationS = 0.5;

    /// <summary>Speeds above 12 m/s (43.2 km/h) are physically impossible for footballers and are treated as tracking errors (brief §5.7).</summary>
    public const double MaxPlausibleSpeedMs = 12.0;

    // ---------------------------------------------------------------- Internal load / ACWR (notes §1–2)

    /// <summary>Acute EWMA window N = 7 days, so λa = 2/(N+1) = 0.25 (Williams et al. 2017).</summary>
    public const int AcuteWindowDays = 7;

    /// <summary>Chronic EWMA window N = 28 days, so λc = 2/(N+1) ≈ 0.0690 (Williams et al. 2017).</summary>
    public const int ChronicWindowDays = 28;

    /// <summary>Chronic EWMA and ACWR are suppressed until the athlete has at least 28 days of history (notes §2.2, §2.4).</summary>
    public const int MinChronicHistoryDays = 28;

    // The 0.8–1.3 band and the 1.5 marker come from coupled rolling-average data (Gabbett 2016). Redline applies them to its
    // default EWMA view only. The uncoupled toggle gets NO band: thresholds don't transfer between methods
    // (coupled = 4U/(U+3); notes §2.3), and there is no published uncoupled equivalent.

    /// <summary>Lower edge of the neutral "typical range" band, 0.8 (Gabbett 2016). EWMA view only. Shown as neutral, never as "safe".</summary>
    public const double AcwrTypicalRangeLow = 0.8;

    /// <summary>Upper edge of the neutral "typical range" band, 1.3 (Gabbett 2016). EWMA view only.</summary>
    public const double AcwrTypicalRangeHigh = 1.3;

    /// <summary>"Rapid increase — review" marker, 1.5 (Gabbett 2016). EWMA view only. A context flag, not an injury prediction (Impellizzeri et al. 2020).</summary>
    public const double AcwrReviewThreshold = 1.5;

    /// <summary>Week-on-week load change that adds a load-context badge, 15% (Gabbett 2016 reported increases ≥ 15% in rugby league data).</summary>
    public const double WeekChangeReviewPct = 15.0;

    /// <summary>Monotony badge threshold, 2.0. A practitioner heuristic: it is NOT in Foster 1998/2001 (notes §1.2).</summary>
    public const double MonotonyHeuristicThreshold = 2.0;

    // ---------------------------------------------------------------- Wellness (notes §3)

    /// <summary>Wellness baseline window: the previous 28 days, excluding today (notes §3.3).</summary>
    public const int WellnessBaselineDays = 28;

    /// <summary>Minimum wellness entries in the baseline window before z-scores are shown (notes §3.3, opinion: 10–14).</summary>
    public const int WellnessMinBaselineEntries = 14;

    /// <summary>SD floor for wellness z-scores on a 1–5 scale, 0.3, so "always answers 3" does not explode (notes §3.3).</summary>
    public const double WellnessSdFloor = 0.3;

    // ---------------------------------------------------------------- HRV (notes §4, AIS HRV best-practice guide 2023)

    /// <summary>Rolling window for the lnRMSSD trend, 7 days (Plews; AIS).</summary>
    public const int HrvRollingDays = 7;

    /// <summary>Minimum valid lnRMSSD values in the 7-day window (Plews: ≥ 3 per week).</summary>
    public const int HrvMinValuesInRollingWindow = 3;

    /// <summary>HRV baseline window, 60 days (AIS).</summary>
    public const int HrvBaselineDays = 60;

    /// <summary>Minimum values before the HRV band is shown; marked "provisional" until 60 days (brief §5.9).</summary>
    public const int HrvMinBaselineValues = 28;

    /// <summary>SWC as a fraction of the within-athlete CV: SWC% = 0.5 × CV60 (AIS).</summary>
    public const double HrvSwcFractionOfCv = 0.5;

    // ---------------------------------------------------------------- Neuromuscular (notes §6–7)

    /// <summary>CMJ baseline needs at least 2 sessions (brief §5.9).</summary>
    public const int CmjMinBaselineSessions = 2;

    /// <summary>
    /// Readiness CMJ baseline = mean of the athlete's previous 6 tests (today excluded). Never "best 2–3 of the season":
    /// with ~20 weekly tests that reference sits ~1.5 SD high and flags most of the squad (Phase 1 review).
    /// </summary>
    public const int CmjBaselineWindowTests = 6;

    /// <summary>Return-to-play CMJ reference = mean of the last 4 tests before the injury.</summary>
    public const int CmjRtpReferenceTests = 4;

    /// <summary>Individual SWC = 0.3 × within-athlete variation (Hopkins 2004).</summary>
    public const double SwcIndividualFactor = 0.3;

    /// <summary>Squad SWC = 0.2 × between-athlete SD (Cohen d = 0.2; Hopkins 2004).</summary>
    public const double SwcSquadFactor = 0.2;

    // ---------------------------------------------------------------- Readiness status + index (brief §5.8, notes §7)

    /// <summary>Amber when a domain is beyond 1 SD in the bad direction (early-detection band; Rebelo et al. 2026).</summary>
    public const double AmberDeviationSd = 1.0;

    /// <summary>Red when a domain is beyond 2 SD in the bad direction (conservative band; Rebelo et al. 2026).</summary>
    public const double RedDeviationSd = 2.0;

    /// <summary>Deviation cap per component in the Readiness Index, 3 SD.</summary>
    public const double ReadinessMaxDeviationSd = 3.0;

    /// <summary>Readiness Index weight for wellness (demo rule, configurable).</summary>
    public const double ReadinessWeightWellness = 10.0;

    /// <summary>Readiness Index weight for HRV (demo rule, configurable).</summary>
    public const double ReadinessWeightHrv = 10.0;

    /// <summary>Readiness Index weight for CMJ (demo rule, configurable).</summary>
    public const double ReadinessWeightCmj = 8.0;

    /// <summary>Readiness Index weight for load context (demo rule, configurable).</summary>
    public const double ReadinessWeightLoad = 6.0;

    /// <summary>
    /// Every default as a ThresholdConfig key/value pair. Keys are stable: the API and the settings screen use them.
    /// </summary>
    public static IReadOnlyList<ThresholdDefault> All { get; } =
    [
        new("Gps.HsrThresholdMs", HsrThresholdMs, "High-speed running threshold (m/s); 19.8 km/h"),
        new("Gps.HsrMinDwellS", HsrMinDwellS, "Minimum HSR dwell (s)"),
        new("Gps.SprintThresholdMs", SprintThresholdMs, "Sprint threshold (m/s); 25.2 km/h"),
        new("Gps.SprintMinDwellS", SprintMinDwellS, "Minimum sprint dwell (s)"),
        new("Gps.IndividualSprintShareOfMss", IndividualSprintShareOfMss, "Individualised sprint threshold as share of MSS"),
        new("Gps.AccelThresholdMs2", AccelThresholdMs2, "High-intensity acceleration threshold (m/s²)"),
        new("Gps.DecelThresholdMs2", DecelThresholdMs2, "High-intensity deceleration threshold (m/s²)"),
        new("Gps.AccelMinDurationS", AccelMinDurationS, "Minimum accel/decel duration (s)"),
        new("Gps.MaxPlausibleSpeedMs", MaxPlausibleSpeedMs, "Speeds above this are tracking errors (m/s)"),
        new("Load.AcuteWindowDays", AcuteWindowDays, "Acute EWMA window N (days)"),
        new("Load.ChronicWindowDays", ChronicWindowDays, "Chronic EWMA window N (days)"),
        new("Load.MinChronicHistoryDays", MinChronicHistoryDays, "History needed before chronic load / ACWR are shown (days)"),
        new("Load.AcwrTypicalRangeLow", AcwrTypicalRangeLow, "Neutral typical-range band, lower edge (EWMA view only)"),
        new("Load.AcwrTypicalRangeHigh", AcwrTypicalRangeHigh, "Neutral typical-range band, upper edge (EWMA view only)"),
        new("Load.AcwrReviewThreshold", AcwrReviewThreshold, "Rapid increase — review (EWMA method)"),
        new("Load.WeekChangeReviewPct", WeekChangeReviewPct, "Week-on-week change badge (%)"),
        new("Load.MonotonyHeuristicThreshold", MonotonyHeuristicThreshold, "Monotony badge (practitioner heuristic)"),
        new("Wellness.BaselineDays", WellnessBaselineDays, "Wellness baseline window (days, excluding today)"),
        new("Wellness.MinBaselineEntries", WellnessMinBaselineEntries, "Entries needed before z-scores are shown"),
        new("Wellness.SdFloor", WellnessSdFloor, "SD floor for wellness z-scores"),
        new("Hrv.RollingDays", HrvRollingDays, "lnRMSSD rolling window (days)"),
        new("Hrv.MinValuesInRollingWindow", HrvMinValuesInRollingWindow, "Minimum values in the rolling window"),
        new("Hrv.BaselineDays", HrvBaselineDays, "HRV baseline window (days)"),
        new("Hrv.MinBaselineValues", HrvMinBaselineValues, "Values needed before the band is shown"),
        new("Hrv.SwcFractionOfCv", HrvSwcFractionOfCv, "SWC as a fraction of CV60"),
        new("Cmj.MinBaselineSessions", CmjMinBaselineSessions, "CMJ sessions needed for a baseline"),
        new("Cmj.BaselineWindowTests", CmjBaselineWindowTests, "Previous CMJ tests averaged for the readiness baseline"),
        new("Cmj.RtpReferenceTests", CmjRtpReferenceTests, "Pre-injury CMJ tests averaged for the RTP reference"),
        new("Stats.SwcIndividualFactor", SwcIndividualFactor, "Individual SWC factor × within-athlete variation"),
        new("Stats.SwcSquadFactor", SwcSquadFactor, "Squad SWC factor × between-athlete SD"),
        new("Readiness.AmberDeviationSd", AmberDeviationSd, "Amber beyond this many SD (bad direction)"),
        new("Readiness.RedDeviationSd", RedDeviationSd, "Red beyond this many SD (bad direction)"),
        new("Readiness.MaxDeviationSd", ReadinessMaxDeviationSd, "Deviation cap per Readiness Index component"),
        new("Readiness.WeightWellness", ReadinessWeightWellness, "Readiness Index weight: wellness"),
        new("Readiness.WeightHrv", ReadinessWeightHrv, "Readiness Index weight: HRV"),
        new("Readiness.WeightCmj", ReadinessWeightCmj, "Readiness Index weight: CMJ"),
        new("Readiness.WeightLoad", ReadinessWeightLoad, "Readiness Index weight: load context"),
    ];
}

/// <summary>A default threshold value with its configuration key and a human-readable description.</summary>
/// <param name="Key">Stable configuration key, e.g. "Gps.HsrThresholdMs".</param>
/// <param name="Value">Default value in the unit named by the key.</param>
/// <param name="Description">What the value controls, for the settings screen.</param>
public sealed record ThresholdDefault(string Key, double Value, string Description);
