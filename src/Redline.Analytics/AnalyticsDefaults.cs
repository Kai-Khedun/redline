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

    /// <summary>Top of the walking zone, 7.2 km/h = 2.0 m/s (Bradley et al. 2010, J Strength Cond Res 24(9):2343–2351, Premier League). Standing is part of it.</summary>
    public const double WalkMaxSpeedMs = 2.0;

    /// <summary>Top of the jogging zone, 14.4 km/h = 4.0 m/s (Bradley et al. 2010). Running is everything between this and high-speed running.</summary>
    public const double JogMaxSpeedMs = 4.0;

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

    /// <summary>
    /// Above this a burst from standing is treated as a tracking error, 9.94 m/s²: two standard deviations above the match-day
    /// mean of the most explosive position (centre-backs, A₀ 8.68 ± 0.63 m/s²; Alonso-Callejo et al. 2022, Sci Rep 12:19266).
    /// Used with <see cref="BestSprintSpeedMs"/>. [ASSUMPTION: the mean is measured; using mean + 2 SD as the cut-off is our choice, not a human limit]
    /// </summary>
    public const double BestStandingAccelMs2 = 9.94;

    /// <summary>The speed at which a burst is taken to have no acceleration left, 10.18 m/s: two standard deviations above the match-day mean of the fastest position (wide midfielders, S₀ 9.50 ± 0.34 m/s; same study). [ASSUMPTION: our cut-off for tracking errors]</summary>
    public const double BestSprintSpeedMs = 10.18;

    /// <summary>A stop that averages more than this is treated as a tracking error, 6.3 m/s²: the top of the 5.7–6.3 m/s² reported for matches (Harper et al. 2022, Sports Med 52:2321–2354). [ASSUMPTION: our cut-off; the source doesn't call it a maximum, so a real stop can be left out]</summary>
    public const double MaxBelievableStopMs2 = 6.3;

    /// <summary>A burst, stop or sprint beyond the cut-offs above is taken for a tracking error; moments within 1 s of one are left out too. Also how long the camera must have seen a player before and after a moment. [ASSUMPTION: our choice]</summary>
    public const double MomentMarginS = 1;

    /// <summary>Speeds above 12 m/s (43.2 km/h) are physically impossible for footballers and are treated as tracking errors (brief §5.7).</summary>
    public const double MaxPlausibleSpeedMs = 12.0;

    /// <summary>
    /// Consumer GPS (phones, watches): fixes the device itself rates worse than 25 m are dropped. [ASSUMPTION: our choice;
    /// phones outdoors usually report 3–10 m.]
    /// </summary>
    public const double GpsMaxErrorM = 25;

    /// <summary>Consumer GPS: more than 10 s without a fix is a pause (watches stop recording when you stop). [ASSUMPTION]</summary>
    public const double GpsPauseGapS = 10;

    /// <summary>Consumer GPS: positions are averaged over 2 s either side, to calm the 1 Hz jitter. [ASSUMPTION]</summary>
    public const double GpsSmoothingReachS = 2;

    /// <summary>GPS, phone or vest: slower than 0.5 m/s counts as standing, so GPS wander isn't added up as distance. [ASSUMPTION]</summary>
    public const double GpsStandingSpeedMs = 0.5;

    /// <summary>
    /// Consumer GPS: top speed is the mean of the fastest 5 s, because one second is mostly error at one fix a second
    /// (10 m sprints at 1 Hz: CV 77%; Jennings et al. 2010, IJSPP 5(3):328–341). The 5 s length is our choice.
    /// </summary>
    public const double GpsFastestWindowS = 5;

    /// <summary>
    /// Fixes per second needed before single sprints are reported. 10 Hz units are the validated ones, 1 Hz and 5 Hz were
    /// limited (Scott, Scott &amp; Kelly 2016, J Strength Cond Res 30(5):1470–1490); 8 leaves room for dropped fixes at 10 Hz.
    /// </summary>
    public const double GpsSprintMinRateHz = 8;

    /// <summary>
    /// Vests: up to half a second without a position is filled with a straight line, so one lost reading doesn't cut a
    /// sprint in two. Filled positions never count towards top speed. [ASSUMPTION: our choice]
    /// </summary>
    public const double VestBridgeGapS = 0.5;

    /// <summary>Vests: more than 5 minutes without a position is a break in the session (half-time, vest switched off), not lost signal. [ASSUMPTION]</summary>
    public const double VestBreakGapS = 300;

    /// <summary>Vests: from 1% of the session without a position the recording is called Fair. [ASSUMPTION: practice guideline, no consensus value]</summary>
    public const double VestFairLostShare = 0.01;

    /// <summary>Vests: from 10% of the session without a position the totals are called unreliable (Poor). [ASSUMPTION: practice guideline, no consensus value]</summary>
    public const double VestPoorLostShare = 0.10;

    /// <summary>
    /// Savitzky–Golay smoothing window for positions, in seconds (Savitzky &amp; Golay 1964, Anal Chem 36:1627). Defined in
    /// seconds so 10 Hz and 25 Hz data get the same smoothing: 0.7 s = 7 samples at 10 Hz, 17 at 25 Hz. The 0.7 s length
    /// is our choice (no consensus value in the literature); it is long enough to stop frame-to-frame jitter reading as speed.
    /// </summary>
    public const double SmoothingWindowS = 0.7;

    /// <summary>
    /// Peak speed = the highest mean speed over 1 s of positions the camera actually saw. 1 s is about how long a flying
    /// 10 m split takes at top speed (the basis of a tested maximal sprint speed), so % MSS compares like with like. Our
    /// choice: on broadcast tracking, single frames during camera moves and extrapolated (off-camera) runs read 36–39 km/h.
    /// </summary>
    public const double PeakSpeedWindowS = 1.0;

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

    /// <summary>
    /// Load ratios are greyed out ("low compliance") when fewer than 80% of sessions in the chronic window have an RPE
    /// (brief §5.2 "grey it out when compliance is low"). The 80% cut-off is our own choice [ASSUMPTION].
    /// </summary>
    public const double MinRpeCompliancePct = 80.0;

    /// <summary>
    /// A missing RPE is imputed (same-session squad median, else the athlete's own median RPE over the previous 28 days)
    /// and multiplied by the athlete's duration; never treated as 0 (Benson et al. 2021).
    /// </summary>
    public const int ImputationWindowDays = 28;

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
    /// with ~20 weekly tests that reference sits ~1.5 SD high and flags most of the squad.
    /// </summary>
    public const int CmjBaselineWindowTests = 6;

    /// <summary>Return-to-play CMJ reference = mean of the last 4 tests before the injury.</summary>
    public const int CmjRtpReferenceTests = 4;

    /// <summary>A CMJ test counts towards today's readiness for 7 days (weekly testing), then the domain reads "no recent test".</summary>
    public const int CmjMaxAgeDays = 7;

    /// <summary>
    /// SD floor for CMJ deviations: 2.5% of the baseline, so two near-identical baseline tests can't make a tiny change look huge.
    /// Inside the between-day CV range of 2–9% reported by McMahon, Lake &amp; Comfort 2018 [ASSUMPTION: value chosen by us].
    /// </summary>
    public const double CmjSdFloorPct = 2.5;

    // ---------------------------------------------------------------- Data Trust (brief §4.8)

    /// <summary>Data Trust looks back 28 days: "check-in compliance (last 28 days)" (brief §4.8), the same as the chronic window.</summary>
    public const int DataTrustWindowDays = 28;

    /// <summary>
    /// A Data Trust share below 80% is marked "low". Same value as the RPE-compliance cut-off but its own key, so editing
    /// one never silently moves the other. [ASSUMPTION: practitioner target, our choice; the wellness baseline itself only
    /// needs 14 of 28 days.]
    /// </summary>
    public const double DataTrustLowSharePct = 80.0;

    // ---------------------------------------------------------------- Return to play (brief §4.7, notes §6 and §11)

    /// <summary>
    /// RTP exposure window: the best session in the last 14 days since the injury counts for the speed and HSR criteria.
    /// Two weekly microcycles, so one lighter week doesn't erase a target already reached. [ASSUMPTION: our choice;
    /// Taberner et al. 2019 (control → chaos) progress running exposure over sessions but give no window.]
    /// </summary>
    public const int RtpExposureWindowDays = 14;

    /// <summary>
    /// The athlete's own match demand = mean HSR distance of their last 5 full matches before the injury (targets are a %
    /// of the player's own pre-injury demands; Taberner et al. 2019). [ASSUMPTION: 5 matches is our choice.]
    /// </summary>
    public const int RtpMatchDemandMatches = 5;

    /// <summary>
    /// A full match for the match demand: at least 75 minutes played, so a cameo doesn't lower the target.
    /// [ASSUMPTION: practitioner convention, our choice.]
    /// </summary>
    public const int RtpFullMatchMinMinutes = 75;

    /// <summary>
    /// Fallback for the match demand when an athlete has no full match before the injury: matches of at least 60 minutes,
    /// still scaled per 90 and labelled as a fallback on the card. [ASSUMPTION: our choice.]
    /// </summary>
    public const int RtpFallbackMatchMinMinutes = 60;

    /// <summary>Individual SWC = 0.3 × within-athlete variation (Hopkins 2004).</summary>
    public const double SwcIndividualFactor = 0.3;

    /// <summary>Squad SWC = 0.2 × between-athlete SD (Cohen d = 0.2; Hopkins 2004).</summary>
    public const double SwcSquadFactor = 0.2;

    // ---------------------------------------------------------------- Youth growth (notes §8.4)

    /// <summary>
    /// Growth faster than 7.2 cm/yr was linked to more growth-related injuries around peak height velocity
    /// (Monasterio et al. 2024, Biol Sport 41(1), PMC10765440). Shown as a note for staff, never a prediction.
    /// </summary>
    public const double RapidGrowthCmPerYear = 7.2;

    /// <summary>Growth velocity needs two measurements at least 60 days apart (re-measure every 3–4 months).</summary>
    public const int GrowthMinIntervalDays = 60;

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
        new(ConfigKeys.GpsHsrThresholdMs, HsrThresholdMs, "High-speed running threshold (m/s); 19.8 km/h"),
        new(ConfigKeys.GpsHsrMinDwellS, HsrMinDwellS, "Minimum HSR dwell (s)"),
        new(ConfigKeys.GpsSprintThresholdMs, SprintThresholdMs, "Sprint threshold (m/s); 25.2 km/h"),
        new(ConfigKeys.GpsSprintMinDwellS, SprintMinDwellS, "Minimum sprint dwell (s)"),
        new(ConfigKeys.GpsIndividualSprintShareOfMss, IndividualSprintShareOfMss, "Individualised sprint threshold as share of MSS"),
        new(ConfigKeys.GpsAccelThresholdMs2, AccelThresholdMs2, "High-intensity acceleration threshold (m/s²)"),
        new(ConfigKeys.GpsDecelThresholdMs2, DecelThresholdMs2, "High-intensity deceleration threshold (m/s²)"),
        new(ConfigKeys.GpsAccelMinDurationS, AccelMinDurationS, "Minimum accel/decel duration (s)"),
        new(ConfigKeys.GpsMaxPlausibleSpeedMs, MaxPlausibleSpeedMs, "Speeds above this are tracking errors (m/s)"),
        new(ConfigKeys.GpsSmoothingWindowS, SmoothingWindowS, "Savitzky–Golay smoothing window for positions (s)"),
        new(ConfigKeys.GpsPeakSpeedWindowS, PeakSpeedWindowS, "Peak speed: best mean over this window of camera-seen positions (s)"),
        new(ConfigKeys.LoadAcuteWindowDays, AcuteWindowDays, "Acute EWMA window N (days)"),
        new(ConfigKeys.LoadChronicWindowDays, ChronicWindowDays, "Chronic EWMA window N (days)"),
        new(ConfigKeys.LoadMinChronicHistoryDays, MinChronicHistoryDays, "History needed before chronic load / ACWR are shown (days)"),
        new(ConfigKeys.LoadAcwrTypicalRangeLow, AcwrTypicalRangeLow, "Neutral typical-range band, lower edge (EWMA view only)"),
        new(ConfigKeys.LoadAcwrTypicalRangeHigh, AcwrTypicalRangeHigh, "Neutral typical-range band, upper edge (EWMA view only)"),
        new(ConfigKeys.LoadAcwrReviewThreshold, AcwrReviewThreshold, "Rapid increase — review (EWMA method)"),
        new(ConfigKeys.LoadWeekChangeReviewPct, WeekChangeReviewPct, "Week-on-week change badge (%)"),
        new(ConfigKeys.LoadMonotonyHeuristicThreshold, MonotonyHeuristicThreshold, "Monotony badge (practitioner heuristic)"),
        new(ConfigKeys.WellnessBaselineDays, WellnessBaselineDays, "Wellness baseline window (days, excluding today)"),
        new(ConfigKeys.WellnessMinBaselineEntries, WellnessMinBaselineEntries, "Entries needed before z-scores are shown"),
        new(ConfigKeys.WellnessSdFloor, WellnessSdFloor, "SD floor for wellness z-scores"),
        new(ConfigKeys.HrvRollingDays, HrvRollingDays, "lnRMSSD rolling window (days)"),
        new(ConfigKeys.HrvMinValuesInRollingWindow, HrvMinValuesInRollingWindow, "Minimum values in the rolling window"),
        new(ConfigKeys.HrvBaselineDays, HrvBaselineDays, "HRV baseline window (days)"),
        new(ConfigKeys.HrvMinBaselineValues, HrvMinBaselineValues, "Values needed before the band is shown"),
        new(ConfigKeys.HrvSwcFractionOfCv, HrvSwcFractionOfCv, "SWC as a fraction of CV60"),
        new(ConfigKeys.CmjMinBaselineSessions, CmjMinBaselineSessions, "CMJ sessions needed for a baseline"),
        new(ConfigKeys.CmjBaselineWindowTests, CmjBaselineWindowTests, "Previous CMJ tests averaged for the readiness baseline"),
        new(ConfigKeys.CmjRtpReferenceTests, CmjRtpReferenceTests, "Pre-injury CMJ tests averaged for the RTP reference"),
        new(ConfigKeys.TrustWindowDays, DataTrustWindowDays, "Data Trust: days looked back for compliance and GPS quality"),
        new(ConfigKeys.TrustLowSharePct, DataTrustLowSharePct, "Data Trust: a share below this % is marked low"),
        new(ConfigKeys.RtpExposureWindowDays, RtpExposureWindowDays, "RTP: best session in this many days counts (speed, HSR)"),
        new(ConfigKeys.RtpMatchDemandMatches, RtpMatchDemandMatches, "RTP: pre-injury full matches averaged for match demand"),
        new(ConfigKeys.RtpFullMatchMinMinutes, RtpFullMatchMinMinutes, "RTP: minutes played for a match to count as full"),
        new(ConfigKeys.RtpFallbackMatchMinMinutes, RtpFallbackMatchMinMinutes, "RTP: minutes for the match-demand fallback (no full match before the injury)"),
        new(ConfigKeys.StatsSwcIndividualFactor, SwcIndividualFactor, "Individual SWC factor × within-athlete variation"),
        new(ConfigKeys.StatsSwcSquadFactor, SwcSquadFactor, "Squad SWC factor × between-athlete SD"),
        new(ConfigKeys.ReadinessAmberDeviationSd, AmberDeviationSd, "Amber beyond this many SD (bad direction)"),
        new(ConfigKeys.ReadinessRedDeviationSd, RedDeviationSd, "Red beyond this many SD (bad direction)"),
        new(ConfigKeys.GrowthRapidGrowthCmPerYear, RapidGrowthCmPerYear, "Growth velocity that adds a 'rapid growth' note (cm/yr)"),
        new(ConfigKeys.GrowthMinIntervalDays, GrowthMinIntervalDays, "Minimum days between two height measurements"),
        new(ConfigKeys.ReadinessMaxDeviationSd, ReadinessMaxDeviationSd, "Deviation cap per Readiness Index component"),
        new(ConfigKeys.ReadinessWeightWellness, ReadinessWeightWellness, "Readiness Index weight: wellness"),
        new(ConfigKeys.ReadinessWeightHrv, ReadinessWeightHrv, "Readiness Index weight: HRV"),
        new(ConfigKeys.ReadinessWeightCmj, ReadinessWeightCmj, "Readiness Index weight: CMJ"),
        new(ConfigKeys.ReadinessWeightLoad, ReadinessWeightLoad, "Readiness Index weight: load context"),
        new(ConfigKeys.LoadMinRpeCompliancePct, MinRpeCompliancePct, "Below this % of rated sessions, load ratios are greyed out"),
        new(ConfigKeys.LoadImputationWindowDays, ImputationWindowDays, "Window for imputing a missing RPE (median rated session load)"),
        new(ConfigKeys.CmjMaxAgeDays, CmjMaxAgeDays, "Days a CMJ test counts towards readiness"),
        new(ConfigKeys.CmjSdFloorPct, CmjSdFloorPct, "SD floor for CMJ deviations (% of baseline)"),
    ];
}

/// <summary>A default threshold value with its configuration key and a human-readable description.</summary>
/// <param name="Key">Stable configuration key, e.g. "Gps.HsrThresholdMs".</param>
/// <param name="Value">Default value in the unit named by the key.</param>
/// <param name="Description">What the value controls, for the settings screen.</param>
public sealed record ThresholdDefault(string Key, double Value, string Description);

/// <summary>Stable configuration keys (ThresholdConfig.Key). Use these constants, never string literals.</summary>
public static class ConfigKeys
{
    /// <summary>Key for <see cref="AnalyticsDefaults.RapidGrowthCmPerYear"/>.</summary>
    public const string GrowthRapidGrowthCmPerYear = "Growth.RapidGrowthCmPerYear";
    /// <summary>Key for <see cref="AnalyticsDefaults.GrowthMinIntervalDays"/>.</summary>
    public const string GrowthMinIntervalDays = "Growth.MinIntervalDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.HsrThresholdMs"/>.</summary>
    public const string GpsHsrThresholdMs = "Gps.HsrThresholdMs";
    /// <summary>Key for <see cref="AnalyticsDefaults.HsrMinDwellS"/>.</summary>
    public const string GpsHsrMinDwellS = "Gps.HsrMinDwellS";
    /// <summary>Key for <see cref="AnalyticsDefaults.SprintThresholdMs"/>.</summary>
    public const string GpsSprintThresholdMs = "Gps.SprintThresholdMs";
    /// <summary>Key for <see cref="AnalyticsDefaults.SprintMinDwellS"/>.</summary>
    public const string GpsSprintMinDwellS = "Gps.SprintMinDwellS";
    /// <summary>Key for <see cref="AnalyticsDefaults.IndividualSprintShareOfMss"/>.</summary>
    public const string GpsIndividualSprintShareOfMss = "Gps.IndividualSprintShareOfMss";
    /// <summary>Key for <see cref="AnalyticsDefaults.AccelThresholdMs2"/>.</summary>
    public const string GpsAccelThresholdMs2 = "Gps.AccelThresholdMs2";
    /// <summary>Key for <see cref="AnalyticsDefaults.DecelThresholdMs2"/>.</summary>
    public const string GpsDecelThresholdMs2 = "Gps.DecelThresholdMs2";
    /// <summary>Key for <see cref="AnalyticsDefaults.AccelMinDurationS"/>.</summary>
    public const string GpsAccelMinDurationS = "Gps.AccelMinDurationS";
    /// <summary>Key for <see cref="AnalyticsDefaults.MaxPlausibleSpeedMs"/>.</summary>
    public const string GpsMaxPlausibleSpeedMs = "Gps.MaxPlausibleSpeedMs";
    /// <summary>Key for <see cref="AnalyticsDefaults.SmoothingWindowS"/>.</summary>
    public const string GpsSmoothingWindowS = "Gps.SmoothingWindowS";
    /// <summary>Key for <see cref="AnalyticsDefaults.PeakSpeedWindowS"/>.</summary>
    public const string GpsPeakSpeedWindowS = "Gps.PeakSpeedWindowS";
    /// <summary>Key for <see cref="AnalyticsDefaults.AcuteWindowDays"/>.</summary>
    public const string LoadAcuteWindowDays = "Load.AcuteWindowDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.ChronicWindowDays"/>.</summary>
    public const string LoadChronicWindowDays = "Load.ChronicWindowDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.MinChronicHistoryDays"/>.</summary>
    public const string LoadMinChronicHistoryDays = "Load.MinChronicHistoryDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.AcwrTypicalRangeLow"/>.</summary>
    public const string LoadAcwrTypicalRangeLow = "Load.AcwrTypicalRangeLow";
    /// <summary>Key for <see cref="AnalyticsDefaults.AcwrTypicalRangeHigh"/>.</summary>
    public const string LoadAcwrTypicalRangeHigh = "Load.AcwrTypicalRangeHigh";
    /// <summary>Key for <see cref="AnalyticsDefaults.AcwrReviewThreshold"/>.</summary>
    public const string LoadAcwrReviewThreshold = "Load.AcwrReviewThreshold";
    /// <summary>Key for <see cref="AnalyticsDefaults.WeekChangeReviewPct"/>.</summary>
    public const string LoadWeekChangeReviewPct = "Load.WeekChangeReviewPct";
    /// <summary>Key for <see cref="AnalyticsDefaults.MonotonyHeuristicThreshold"/>.</summary>
    public const string LoadMonotonyHeuristicThreshold = "Load.MonotonyHeuristicThreshold";
    /// <summary>Key for <see cref="AnalyticsDefaults.WellnessBaselineDays"/>.</summary>
    public const string WellnessBaselineDays = "Wellness.BaselineDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.WellnessMinBaselineEntries"/>.</summary>
    public const string WellnessMinBaselineEntries = "Wellness.MinBaselineEntries";
    /// <summary>Key for <see cref="AnalyticsDefaults.WellnessSdFloor"/>.</summary>
    public const string WellnessSdFloor = "Wellness.SdFloor";
    /// <summary>Key for <see cref="AnalyticsDefaults.HrvRollingDays"/>.</summary>
    public const string HrvRollingDays = "Hrv.RollingDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.HrvMinValuesInRollingWindow"/>.</summary>
    public const string HrvMinValuesInRollingWindow = "Hrv.MinValuesInRollingWindow";
    /// <summary>Key for <see cref="AnalyticsDefaults.HrvBaselineDays"/>.</summary>
    public const string HrvBaselineDays = "Hrv.BaselineDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.HrvMinBaselineValues"/>.</summary>
    public const string HrvMinBaselineValues = "Hrv.MinBaselineValues";
    /// <summary>Key for <see cref="AnalyticsDefaults.HrvSwcFractionOfCv"/>.</summary>
    public const string HrvSwcFractionOfCv = "Hrv.SwcFractionOfCv";
    /// <summary>Key for <see cref="AnalyticsDefaults.CmjMinBaselineSessions"/>.</summary>
    public const string CmjMinBaselineSessions = "Cmj.MinBaselineSessions";
    /// <summary>Key for <see cref="AnalyticsDefaults.CmjBaselineWindowTests"/>.</summary>
    public const string CmjBaselineWindowTests = "Cmj.BaselineWindowTests";
    /// <summary>Key for <see cref="AnalyticsDefaults.CmjRtpReferenceTests"/>.</summary>
    public const string CmjRtpReferenceTests = "Cmj.RtpReferenceTests";
    /// <summary>Key for <see cref="AnalyticsDefaults.DataTrustWindowDays"/>.</summary>
    public const string TrustWindowDays = "Trust.WindowDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.DataTrustLowSharePct"/>.</summary>
    public const string TrustLowSharePct = "Trust.LowSharePct";
    /// <summary>Key for <see cref="AnalyticsDefaults.RtpExposureWindowDays"/>.</summary>
    public const string RtpExposureWindowDays = "Rtp.ExposureWindowDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.RtpMatchDemandMatches"/>.</summary>
    public const string RtpMatchDemandMatches = "Rtp.MatchDemandMatches";
    /// <summary>Key for <see cref="AnalyticsDefaults.RtpFullMatchMinMinutes"/>.</summary>
    public const string RtpFullMatchMinMinutes = "Rtp.FullMatchMinMinutes";
    /// <summary>Key for <see cref="AnalyticsDefaults.RtpFallbackMatchMinMinutes"/>.</summary>
    public const string RtpFallbackMatchMinMinutes = "Rtp.FallbackMatchMinMinutes";
    /// <summary>Key for <see cref="AnalyticsDefaults.SwcIndividualFactor"/>.</summary>
    public const string StatsSwcIndividualFactor = "Stats.SwcIndividualFactor";
    /// <summary>Key for <see cref="AnalyticsDefaults.SwcSquadFactor"/>.</summary>
    public const string StatsSwcSquadFactor = "Stats.SwcSquadFactor";
    /// <summary>Key for <see cref="AnalyticsDefaults.AmberDeviationSd"/>.</summary>
    public const string ReadinessAmberDeviationSd = "Readiness.AmberDeviationSd";
    /// <summary>Key for <see cref="AnalyticsDefaults.RedDeviationSd"/>.</summary>
    public const string ReadinessRedDeviationSd = "Readiness.RedDeviationSd";
    /// <summary>Key for <see cref="AnalyticsDefaults.ReadinessMaxDeviationSd"/>.</summary>
    public const string ReadinessMaxDeviationSd = "Readiness.MaxDeviationSd";
    /// <summary>Key for <see cref="AnalyticsDefaults.ReadinessWeightWellness"/>.</summary>
    public const string ReadinessWeightWellness = "Readiness.WeightWellness";
    /// <summary>Key for <see cref="AnalyticsDefaults.ReadinessWeightHrv"/>.</summary>
    public const string ReadinessWeightHrv = "Readiness.WeightHrv";
    /// <summary>Key for <see cref="AnalyticsDefaults.ReadinessWeightCmj"/>.</summary>
    public const string ReadinessWeightCmj = "Readiness.WeightCmj";
    /// <summary>Key for <see cref="AnalyticsDefaults.ReadinessWeightLoad"/>.</summary>
    public const string ReadinessWeightLoad = "Readiness.WeightLoad";
    /// <summary>Key for <see cref="AnalyticsDefaults.MinRpeCompliancePct"/>.</summary>
    public const string LoadMinRpeCompliancePct = "Load.MinRpeCompliancePct";
    /// <summary>Key for <see cref="AnalyticsDefaults.ImputationWindowDays"/>.</summary>
    public const string LoadImputationWindowDays = "Load.ImputationWindowDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.CmjMaxAgeDays"/>.</summary>
    public const string CmjMaxAgeDays = "Cmj.MaxAgeDays";
    /// <summary>Key for <see cref="AnalyticsDefaults.CmjSdFloorPct"/>.</summary>
    public const string CmjSdFloorPct = "Cmj.SdFloorPct";
}
