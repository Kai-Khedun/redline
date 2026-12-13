namespace Redline.Analytics.Neuromuscular;

/// <summary>One CMJ test session (value = mean of the best 2 of 3 trials).</summary>
/// <param name="Date">Test date.</param>
/// <param name="JumpHeightCm">Jump height (cm).</param>
/// <param name="RsiMod">RSImod = jump height (m) / time to take-off (s), if measured.</param>
public sealed record CmjTestInput(DateOnly Date, double JumpHeightCm, double? RsiMod);

/// <summary>Latest CMJ versus the athlete's rolling baseline, with signal-vs-noise context.</summary>
/// <param name="Availability">Whether the change can be shown (NoRecentData when the latest test is older than 7 days).</param>
/// <param name="Baseline">Previous tests vs the 2 needed.</param>
/// <param name="LatestDate">Date of the latest test.</param>
/// <param name="LatestCm">Latest jump height.</param>
/// <param name="BaselineCm">Mean of the previous (up to 6) tests.</param>
/// <param name="WithinSdCm">Sample SD of those tests.</param>
/// <param name="SdUsedCm">max(SD, 2.5% of baseline).</param>
/// <param name="ChangeCm">Latest − baseline.</param>
/// <param name="ChangePct">Change as % of baseline.</param>
/// <param name="DeviationSd">Change / SdUsed (negative = lower than usual).</param>
/// <param name="TypicalErrorCm">TE = SD(differences between consecutive baseline tests) / √2 (floored like the SD).</param>
/// <param name="SwcCm">SWC = 0.3 × within-athlete SD, using the floored SD (Hopkins 2004).</param>
/// <param name="IsWithinNoise">|change| ≤ TE: render faded, "within noise".</param>
/// <param name="IsRealChange">|change| &gt; SWC and &gt; TE.</param>
/// <param name="LatestRsiMod">Latest RSImod.</param>
/// <param name="BaselineRsiMod">Mean RSImod of the baseline tests that have one.</param>
public sealed record CmjResult(
    MetricAvailability Availability,
    HistoryProgress Baseline,
    DateOnly? LatestDate,
    double? LatestCm,
    double? BaselineCm,
    double? WithinSdCm,
    double? SdUsedCm,
    double? ChangeCm,
    double? ChangePct,
    double? DeviationSd,
    double? TypicalErrorCm,
    double? SwcCm,
    bool IsWithinNoise,
    bool IsRealChange,
    double? LatestRsiMod,
    double? BaselineRsiMod);

/// <summary>
/// Countermovement jump monitoring. Report jump height + RSImod only (FT:CT is redundant, r ≈ 0.94; McMahon et al. 2018).
/// </summary>
public static class CmjChange
{
    /// <summary>
    ///   baseline = mean of the athlete's previous k tests (k = 6, min 2; the latest test excluded) — never "best of season"
    ///   SD_used  = max(SD(previous tests), 2.5% × baseline)
    ///   deviation (SD units) = (latest − baseline) / SD_used
    ///   TE  = SD(consecutive differences of the previous tests) / √2   (Hopkins; needs ≥ 3 tests, else TE = SD_used)
    ///   SWC = 0.3 × SD_used                                             (Hopkins 2004, individual SWC; floored like the SD)
    ///   "within noise" when |Δ| ≤ TE; "real" when |Δ| &gt; SWC and |Δ| &gt; TE.
    /// </summary>
    /// <param name="tests">All the athlete's CMJ tests.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Baseline window, minimum tests, freshness and SD floor.</param>
    /// <param name="consented">False when GPS &amp; performance consent (which covers jump tests) is not active today.</param>
    public static CmjResult Compute(IEnumerable<CmjTestInput> tests, DateOnly asOf, AnalyticsConfig config, bool consented)
    {
        var ordered = tests.Where(t => t.Date <= asOf).OrderBy(t => t.Date).ToList();
        var latest = ordered.LastOrDefault();
        var previous = latest is null ? [] : ordered.Where(t => t.Date < latest.Date).TakeLast(config.CmjBaselineWindowTests).ToList();
        var progress = new HistoryProgress(previous.Count, config.CmjMinBaselineSessions, "tests");

        if (!consented)
        {
            return new CmjResult(MetricAvailability.NotConsented, new HistoryProgress(0, config.CmjMinBaselineSessions, "tests"),
                null, null, null, null, null, null, null, null, null, null, false, false, null, null);
        }

        if (latest is null || !progress.IsMet)
        {
            return new CmjResult(MetricAvailability.BuildingBaseline, progress, latest?.Date, latest?.JumpHeightCm,
                null, null, null, null, null, null, null, null, false, false, latest?.RsiMod, null);
        }

        var heights = previous.Select(t => t.JumpHeightCm).ToList();
        double baseline = Stats.Mean(heights);
        double withinSd = Stats.SampleSd(heights);
        double floor = baseline * config.CmjSdFloorPct / 100;
        double sdUsed = Math.Max(withinSd, floor);

        double change = latest.JumpHeightCm - baseline;
        double changePct = change / baseline * 100;
        double deviation = change / sdUsed;

        var differences = heights.Zip(heights.Skip(1), (a, b) => b - a).ToList();
        double typicalError = differences.Count >= 2 ? Math.Max(Stats.SampleSd(differences) / Math.Sqrt(2), floor) : sdUsed;
        double swc = config.SwcIndividualFactor * sdUsed;
        bool withinNoise = Math.Abs(change) <= typicalError;
        bool real = Math.Abs(change) > swc && Math.Abs(change) > typicalError;

        var rsi = previous.Where(t => t.RsiMod is not null).Select(t => t.RsiMod!.Value).ToList();
        double? baselineRsi = rsi.Count > 0 ? Stats.Mean(rsi) : null;

        bool recent = latest.Date >= asOf.AddDays(-(config.CmjMaxAgeDays - 1));
        var availability = recent ? MetricAvailability.Available : MetricAvailability.NoRecentData;
        return new CmjResult(availability, progress, latest.Date, latest.JumpHeightCm, baseline, withinSd, sdUsed, change,
            changePct, deviation, typicalError, swc, withinNoise, real, latest.RsiMod, baselineRsi);
    }

    /// <summary>
    /// Return-to-play check: latest CMJ as % of the pre-injury reference, reference = mean of the last 4 tests before the
    /// injury. Null when there is no test since the injury or no pre-injury test.
    /// </summary>
    /// <param name="tests">All the athlete's CMJ tests.</param>
    /// <param name="injuryDate">Date of injury.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Reference test count.</param>
    public static double? PercentOfPreInjury(IEnumerable<CmjTestInput> tests, DateOnly injuryDate, DateOnly asOf, AnalyticsConfig config)
    {
        var ordered = tests.Where(t => t.Date <= asOf).OrderBy(t => t.Date).ToList();
        var before = ordered.Where(t => t.Date < injuryDate).TakeLast(config.CmjRtpReferenceTests).ToList();
        var latestAfter = ordered.LastOrDefault(t => t.Date > injuryDate); // a test on the injury day itself isn't "since" the injury
        if (before.Count == 0 || latestAfter is null)
        {
            return null;
        }
        return latestAfter.JumpHeightCm / Stats.Mean([.. before.Select(t => t.JumpHeightCm)]) * 100;
    }
}
