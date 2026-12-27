namespace Redline.Analytics;

/// <summary>
/// The thresholds one squad uses: <see cref="AnalyticsDefaults"/> with that squad's ThresholdConfig overrides applied.
/// Every calculator takes one of these, so a changed threshold changes every metric the same way.
/// </summary>
public sealed class AnalyticsConfig
{
    private readonly Dictionary<string, double> _values;

    private AnalyticsConfig(Dictionary<string, double> values) => _values = values;

    /// <summary>All defaults, no overrides.</summary>
    public static AnalyticsConfig Default { get; } = FromOverrides(new Dictionary<string, double>());

    /// <summary>
    /// Defaults plus overrides. Unknown keys are rejected so a typo can't be silently ignored, and the combined values are
    /// range-checked so a bad setting fails here with a clear message instead of deep inside a calculation.
    /// </summary>
    /// <param name="overrides">Key/value pairs, keys from <see cref="ConfigKeys"/>.</param>
    public static AnalyticsConfig FromOverrides(IReadOnlyDictionary<string, double> overrides)
    {
        var values = AnalyticsDefaults.All.ToDictionary(d => d.Key, d => d.Value);
        foreach (var (key, value) in overrides)
        {
            if (!values.ContainsKey(key))
            {
                throw new ArgumentException($"Unknown threshold key '{key}'.", nameof(overrides));
            }
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentException($"Threshold '{key}' must be a finite number.", nameof(overrides));
            }
            values[key] = value;
        }
        var config = new AnalyticsConfig(values);
        config.Validate();
        return config;
    }

    private void Validate()
    {
        var problems = new List<string>();
        void Require(bool ok, string message)
        {
            if (!ok)
            {
                problems.Add(message);
            }
        }

        Require(AcuteWindowDays >= 1 && AcuteWindowDays < ChronicWindowDays, "acute window must be ≥ 1 day and shorter than the chronic window");
        Require(ChronicWindowDays <= MinChronicHistoryDays, "chronic window must not exceed the minimum chronic history");
        Require(MinChronicHistoryDays >= 28, "minimum chronic history must be ≥ 28 days (the uncoupled ratio needs 4 weeks)");
        Require(AcwrTypicalRangeLow > 0 && AcwrTypicalRangeLow < AcwrTypicalRangeHigh && AcwrTypicalRangeHigh <= AcwrReviewThreshold,
            "ACWR bands must satisfy 0 < low < high ≤ review marker");
        Require(WeekChangeReviewPct > 0 && MonotonyHeuristicThreshold > 0, "week-change and monotony thresholds must be positive");
        Require(MinRpeCompliancePct is >= 0 and <= 100, "RPE compliance cut-off must be 0–100%");
        Require(ImputationWindowDays >= 1 && WellnessBaselineDays >= 1 && HrvRollingDays >= 1 && HrvBaselineDays >= HrvRollingDays,
            "windows must be ≥ 1 day and the HRV baseline at least as long as the rolling window");
        Require(WellnessMinBaselineEntries >= 2 && HrvMinBaselineValues >= 2 && HrvMinValuesInRollingWindow >= 1,
            "wellness and HRV baselines need ≥ 2 values (a sample SD needs two)");
        Require(CmjMinBaselineSessions >= 2 && CmjBaselineWindowTests >= CmjMinBaselineSessions && CmjRtpReferenceTests >= 1 && CmjMaxAgeDays >= 1,
            "CMJ baseline needs ≥ 2 tests and a window at least that long");
        Require(DataTrustWindowDays >= 1 && DataTrustLowSharePct is > 0 and <= 100, "the Data Trust window must be ≥ 1 day and the low share 0–100%");
        Require(RtpExposureWindowDays >= 1 && RtpMatchDemandMatches >= 1 && RtpFullMatchMinMinutes >= 1,
            "RTP windows and counts must be ≥ 1");
        Require(RtpFallbackMatchMinMinutes >= 1 && RtpFallbackMatchMinMinutes <= RtpFullMatchMinMinutes,
            "the RTP fallback minutes must be ≥ 1 and no more than a full match's");
        Require(WellnessSdFloor > 0 && CmjSdFloorPct > 0 && HrvSwcFractionOfCv > 0 && SwcIndividualFactor >= 0,
            "SD floors and SWC fractions must be positive");
        Require(AmberDeviationSd > 0 && AmberDeviationSd < RedDeviationSd && ReadinessMaxDeviationSd > 0,
            "readiness thresholds must satisfy 0 < amber < red and the cap must be positive");
        Require(ReadinessWeightWellness >= 0 && ReadinessWeightHrv >= 0 && ReadinessWeightCmj >= 0 && ReadinessWeightLoad >= 0,
            "readiness weights must not be negative");
        Require(HsrThresholdMs > AnalyticsDefaults.JogMaxSpeedMs && HsrThresholdMs < SprintThresholdMs && SprintThresholdMs < MaxPlausibleSpeedMs,
            "speed thresholds must satisfy jogging (4 m/s) < HSR < sprint < max plausible speed");
        Require(DecelThresholdMs2 < 0 && AccelThresholdMs2 > 0, "decel threshold must be negative and accel threshold positive");
        Require(HsrMinDwellS > 0 && SprintMinDwellS > 0 && AccelMinDurationS > 0, "minimum effort durations must be positive");
        Require(SmoothingWindowS > 0 && SmoothingWindowS <= 2, "the smoothing window must be between 0 and 2 s");
        Require(PeakSpeedWindowS > 0 && PeakSpeedWindowS <= 5, "the peak-speed window must be between 0 and 5 s");
        Require(RapidGrowthCmPerYear > 0 && GrowthMinIntervalDays >= 1, "growth thresholds must be positive");

        if (problems.Count > 0)
        {
            throw new ArgumentException("Invalid thresholds: " + string.Join("; ", problems) + ".");
        }
    }

    /// <summary>The value for a key from <see cref="ConfigKeys"/>.</summary>
    /// <param name="key">Configuration key.</param>
    public double Get(string key) => _values[key];

    private int GetInt(string key) => (int)Math.Round(_values[key]);

    /// <summary>HSR threshold (m/s).</summary>
    public double HsrThresholdMs => Get(ConfigKeys.GpsHsrThresholdMs);
    /// <summary>Minimum HSR dwell (s).</summary>
    public double HsrMinDwellS => Get(ConfigKeys.GpsHsrMinDwellS);
    /// <summary>Sprint threshold (m/s).</summary>
    public double SprintThresholdMs => Get(ConfigKeys.GpsSprintThresholdMs);
    /// <summary>Minimum sprint dwell (s).</summary>
    public double SprintMinDwellS => Get(ConfigKeys.GpsSprintMinDwellS);
    /// <summary>Acceleration threshold (m/s²).</summary>
    public double AccelThresholdMs2 => Get(ConfigKeys.GpsAccelThresholdMs2);
    /// <summary>Deceleration threshold (negative m/s²).</summary>
    public double DecelThresholdMs2 => Get(ConfigKeys.GpsDecelThresholdMs2);
    /// <summary>Minimum accel/decel duration (s).</summary>
    public double AccelMinDurationS => Get(ConfigKeys.GpsAccelMinDurationS);
    /// <summary>Speeds above this are tracking errors (m/s).</summary>
    public double MaxPlausibleSpeedMs => Get(ConfigKeys.GpsMaxPlausibleSpeedMs);
    /// <summary>Savitzky–Golay smoothing window (s).</summary>
    public double SmoothingWindowS => Get(ConfigKeys.GpsSmoothingWindowS);
    /// <summary>Peak-speed window (s).</summary>
    public double PeakSpeedWindowS => Get(ConfigKeys.GpsPeakSpeedWindowS);

    /// <summary>Acute EWMA window N (days).</summary>
    public int AcuteWindowDays => GetInt(ConfigKeys.LoadAcuteWindowDays);
    /// <summary>Chronic EWMA window N (days).</summary>
    public int ChronicWindowDays => GetInt(ConfigKeys.LoadChronicWindowDays);
    /// <summary>History needed before chronic load and ACWR are shown (days).</summary>
    public int MinChronicHistoryDays => GetInt(ConfigKeys.LoadMinChronicHistoryDays);
    /// <summary>Typical-range band, lower edge (EWMA view only).</summary>
    public double AcwrTypicalRangeLow => Get(ConfigKeys.LoadAcwrTypicalRangeLow);
    /// <summary>Typical-range band, upper edge (EWMA view only).</summary>
    public double AcwrTypicalRangeHigh => Get(ConfigKeys.LoadAcwrTypicalRangeHigh);
    /// <summary>Rapid-increase review marker (EWMA view only).</summary>
    public double AcwrReviewThreshold => Get(ConfigKeys.LoadAcwrReviewThreshold);
    /// <summary>Week-on-week change that adds a load badge (%).</summary>
    public double WeekChangeReviewPct => Get(ConfigKeys.LoadWeekChangeReviewPct);
    /// <summary>Monotony badge threshold (heuristic).</summary>
    public double MonotonyHeuristicThreshold => Get(ConfigKeys.LoadMonotonyHeuristicThreshold);
    /// <summary>Below this % of rated sessions in the chronic window, load ratios are greyed out.</summary>
    public double MinRpeCompliancePct => Get(ConfigKeys.LoadMinRpeCompliancePct);
    /// <summary>Window for imputing a missing RPE (days).</summary>
    public int ImputationWindowDays => GetInt(ConfigKeys.LoadImputationWindowDays);

    /// <summary>Wellness baseline window (days, excluding today).</summary>
    public int WellnessBaselineDays => GetInt(ConfigKeys.WellnessBaselineDays);
    /// <summary>Entries needed before wellness z-scores are shown.</summary>
    public int WellnessMinBaselineEntries => GetInt(ConfigKeys.WellnessMinBaselineEntries);
    /// <summary>SD floor for wellness z-scores.</summary>
    public double WellnessSdFloor => Get(ConfigKeys.WellnessSdFloor);

    /// <summary>lnRMSSD rolling window (days).</summary>
    public int HrvRollingDays => GetInt(ConfigKeys.HrvRollingDays);
    /// <summary>Minimum values in the rolling window.</summary>
    public int HrvMinValuesInRollingWindow => GetInt(ConfigKeys.HrvMinValuesInRollingWindow);
    /// <summary>HRV baseline window (days).</summary>
    public int HrvBaselineDays => GetInt(ConfigKeys.HrvBaselineDays);
    /// <summary>Values needed before the HRV band is shown.</summary>
    public int HrvMinBaselineValues => GetInt(ConfigKeys.HrvMinBaselineValues);
    /// <summary>SWC as a fraction of CV60.</summary>
    public double HrvSwcFractionOfCv => Get(ConfigKeys.HrvSwcFractionOfCv);

    /// <summary>CMJ tests needed for a baseline.</summary>
    public int CmjMinBaselineSessions => GetInt(ConfigKeys.CmjMinBaselineSessions);
    /// <summary>Previous CMJ tests averaged for the readiness baseline.</summary>
    public int CmjBaselineWindowTests => GetInt(ConfigKeys.CmjBaselineWindowTests);
    /// <summary>Pre-injury CMJ tests averaged for the RTP reference.</summary>
    public int CmjRtpReferenceTests => GetInt(ConfigKeys.CmjRtpReferenceTests);
    /// <summary>Data Trust: days looked back for compliance and GPS quality.</summary>
    public int DataTrustWindowDays => GetInt(ConfigKeys.TrustWindowDays);
    /// <summary>Data Trust: a share below this % is marked low.</summary>
    public double DataTrustLowSharePct => Get(ConfigKeys.TrustLowSharePct);
    /// <summary>RTP: the best session in this many days counts for the speed and HSR criteria.</summary>
    public int RtpExposureWindowDays => GetInt(ConfigKeys.RtpExposureWindowDays);
    /// <summary>RTP: pre-injury full matches averaged for the match demand.</summary>
    public int RtpMatchDemandMatches => GetInt(ConfigKeys.RtpMatchDemandMatches);
    /// <summary>RTP: minutes played for a match to count as full.</summary>
    public int RtpFullMatchMinMinutes => GetInt(ConfigKeys.RtpFullMatchMinMinutes);
    /// <summary>RTP: minutes for the match-demand fallback, used only when there is no full match before the injury.</summary>
    public int RtpFallbackMatchMinMinutes => GetInt(ConfigKeys.RtpFallbackMatchMinMinutes);
    /// <summary>Days a CMJ test counts towards readiness.</summary>
    public int CmjMaxAgeDays => GetInt(ConfigKeys.CmjMaxAgeDays);
    /// <summary>SD floor for CMJ deviations (% of baseline).</summary>
    public double CmjSdFloorPct => Get(ConfigKeys.CmjSdFloorPct);
    /// <summary>Individual SWC factor.</summary>
    public double SwcIndividualFactor => Get(ConfigKeys.StatsSwcIndividualFactor);

    /// <summary>Growth velocity that adds a "rapid growth" note (cm/yr).</summary>
    public double RapidGrowthCmPerYear => Get(ConfigKeys.GrowthRapidGrowthCmPerYear);
    /// <summary>Minimum days between two height measurements for a velocity.</summary>
    public int GrowthMinIntervalDays => GetInt(ConfigKeys.GrowthMinIntervalDays);

    /// <summary>Amber beyond this many SD (or SWC for HRV) in the bad direction.</summary>
    public double AmberDeviationSd => Get(ConfigKeys.ReadinessAmberDeviationSd);
    /// <summary>Red beyond this many SD (or SWC for HRV) in the bad direction.</summary>
    public double RedDeviationSd => Get(ConfigKeys.ReadinessRedDeviationSd);
    /// <summary>Deviation cap per Readiness Index component.</summary>
    public double ReadinessMaxDeviationSd => Get(ConfigKeys.ReadinessMaxDeviationSd);
    /// <summary>Readiness Index weight: wellness.</summary>
    public double ReadinessWeightWellness => Get(ConfigKeys.ReadinessWeightWellness);
    /// <summary>Readiness Index weight: HRV.</summary>
    public double ReadinessWeightHrv => Get(ConfigKeys.ReadinessWeightHrv);
    /// <summary>Readiness Index weight: CMJ.</summary>
    public double ReadinessWeightCmj => Get(ConfigKeys.ReadinessWeightCmj);
    /// <summary>Readiness Index weight: load context.</summary>
    public double ReadinessWeightLoad => Get(ConfigKeys.ReadinessWeightLoad);
}
