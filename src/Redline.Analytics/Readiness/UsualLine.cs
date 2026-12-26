using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Wellness;

namespace Redline.Analytics.Readiness;

/// <summary>Where a value lies against the athlete's own usual range.</summary>
public enum UsualSide
{
    /// <summary>Under the range.</summary>
    Below,
    /// <summary>In the range, its edges included.</summary>
    Inside,
    /// <summary>Over the range.</summary>
    Above,
}

/// <summary>One day (or one test) of a line. A missing value or range is null, never a guess.</summary>
/// <param name="Date">The day.</param>
/// <param name="Value">What was measured, or null when there is nothing for that day.</param>
/// <param name="Low">Lower edge of the athlete's usual range as it was that day, or null while the baseline is building.</param>
/// <param name="High">Upper edge.</param>
public readonly record struct UsualPoint(DateOnly Date, double? Value, double? Low, double? High)
{
    /// <summary>The side the value is on, or null when either the value or the range is missing.</summary>
    public UsualSide? Side => Value is not double v || Low is not double low || High is not double high ? null
        : v < low ? UsualSide.Below : v > high ? UsualSide.Above : UsualSide.Inside;
}

/// <summary>
/// "Your line": a measurement over time, drawn over the athlete's own usual range. It adds no rule of its own. The morning,
/// heart-rate and jump ranges are the status's own, written as two edges: at the default thresholds, a value recent enough
/// to grade is below its range exactly when <see cref="ReadinessEngine"/> grades that area amber or red. Training uses the
/// typical range of the acute vs chronic chart, which never changes the status. Every range comes from the athlete's own
/// history up to that day, never from the squad.
/// </summary>
public static class UsualLine
{
    /// <summary>
    /// Morning answers: value = wellness z that day; range = 0 ± the amber line (1 SD of the athlete's previous 28 days;
    /// notes §3.3, Rebelo et al. 2026). The unit is SDs, so the range is a straight band.
    /// </summary>
    /// <param name="answers">All the athlete's check-ins.</param>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="config">Baseline window, minimum entries and the amber line.</param>
    public static IReadOnlyList<UsualPoint> Mornings(IReadOnlyList<WellnessAnswer> answers, DateOnly from, DateOnly to, AnalyticsConfig config) =>
        [.. Days(from, to).Select(date =>
        {
            var day = WellnessScores.Compute(answers, date, config, consented: true);
            return day.Baseline.IsMet
                ? new UsualPoint(date, day.WellnessZ, -config.AmberDeviationSd, config.AmberDeviationSd)
                : new UsualPoint(date, null, null, null);
        })];

    /// <summary>
    /// Heart-rate variability: value = 7-day mean lnRMSSD; range = 60-day mean ± 0.5 × the 60-day SD (SWC% = 0.5 × CV,
    /// AIS HRV Best Practice Guidelines 2023; the conversion to ln units is ours), as in <see cref="HrvTrend"/>.
    /// </summary>
    /// <param name="readings">All the athlete's readings.</param>
    /// <param name="historyStart">First day of the athlete's history.</param>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="config">Windows and SWC fraction.</param>
    public static IReadOnlyList<UsualPoint> HeartRateVariability(IReadOnlyList<HrvReadingInput> readings, DateOnly historyStart, DateOnly from, DateOnly to, AnalyticsConfig config) =>
        [.. Days(from, to).Select(date =>
        {
            var day = HrvTrend.Compute(readings, date, historyStart, config, consented: true);
            return day.Availability == MetricAvailability.Available
                ? new UsualPoint(date, day.Rolling7, day.BandLower, day.BandUpper)
                : new UsualPoint(date, null, null, null);
        })];

    /// <summary>
    /// Jump tests: value = jump height; range = mean of the previous tests ± the larger of the test's own noise (typical
    /// error) and the amber line (1 SD), because a change counts only when it is bigger than both (Hopkins 2004;
    /// <see cref="ReadinessEngine.FromCmj"/>).
    /// </summary>
    /// <param name="tests">All the athlete's tests.</param>
    /// <param name="asOf">Last day.</param>
    /// <param name="count">How many of the newest tests to return.</param>
    /// <param name="config">Baseline window, minimum tests, SD floor and the amber line.</param>
    public static IReadOnlyList<UsualPoint> Jumps(IReadOnlyList<CmjTestInput> tests, DateOnly asOf, int count, AnalyticsConfig config) =>
        [.. tests.Where(t => t.Date <= asOf).OrderBy(t => t.Date).TakeLast(count).Select(test =>
        {
            var then = CmjChange.Compute(tests, test.Date, config, consented: true);
            if (then.BaselineCm is not double baseline)
            {
                return new UsualPoint(test.Date, test.JumpHeightCm, null, null);
            }
            double reach = Math.Max(then.TypicalErrorCm!.Value, config.AmberDeviationSd * then.SdUsedCm!.Value);
            return new UsualPoint(test.Date, test.JumpHeightCm, baseline - reach, baseline + reach);
        })];

    /// <summary>
    /// Training: value = acute load (7-day EWMA, AU/day); range = 0.8 to 1.3 times the chronic load (28-day EWMA), the
    /// neutral "typical range" of Gabbett 2016 with the EWMA of Williams et al. 2017. It describes training. It says
    /// nothing about whether an athlete is safe (Impellizzeri et al. 2020).
    /// </summary>
    /// <param name="daily">Daily loads up to the last day, from <see cref="DailyLoadSeries.Build"/>.</param>
    /// <param name="days">How many of the newest days to return.</param>
    /// <param name="config">Windows, history rule and range.</param>
    public static IReadOnlyList<UsualPoint> Training(IReadOnlyList<DailyLoad> daily, int days, AnalyticsConfig config)
    {
        var loads = daily.Select(d => d.LoadAu).ToList();
        var acute = Ewma.Series(loads, config.AcuteWindowDays);
        var chronic = Ewma.Series(loads, config.ChronicWindowDays);
        return [.. Enumerable.Range(0, daily.Count).TakeLast(days).Select(i =>
            i + 1 < config.MinChronicHistoryDays || chronic[i] <= 0
                ? new UsualPoint(daily[i].Date, null, null, null)
                : new UsualPoint(daily[i].Date, acute[i], chronic[i] * config.AcwrTypicalRangeLow, chronic[i] * config.AcwrTypicalRangeHigh))];
    }

    private static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            yield return date;
        }
    }
}
