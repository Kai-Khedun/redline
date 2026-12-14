using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;

namespace Redline.Analytics.Rtp;

/// <summary>One GPS session of the athlete, for the return-to-play checks.</summary>
/// <param name="Date">Session date.</param>
/// <param name="IsMatch">A match (for the athlete's own match demand).</param>
/// <param name="MinutesPlayed">Minutes the athlete took part.</param>
/// <param name="MaxSpeedMs">Peak speed in the session (m/s).</param>
/// <param name="HsrDistanceM">High-speed running distance (m).</param>
public sealed record RtpSessionInput(DateOnly Date, bool IsMatch, int MinutesPlayed, double MaxSpeedMs, double HsrDistanceM);

/// <summary>A live RTP value: current ÷ reference as a percent, or why it can't be worked out yet.</summary>
/// <param name="Percent">Current as % of the reference, or null.</param>
/// <param name="Current">The athlete's current value (unit of the metric), or null.</param>
/// <param name="Reference">The pre-injury reference it is compared with, or null.</param>
/// <param name="CurrentOn">The day the current value comes from, or null.</param>
/// <param name="Missing">What is missing when <paramref name="Percent"/> is null.</param>
/// <param name="Basis">Set when the reference came from a fallback (e.g. shorter matches), to show next to the value.</param>
public sealed record RtpValue(double? Percent, double? Current, double? Reference, DateOnly? CurrentOn, string? Missing, string? Basis = null)
{
    /// <summary>A value that can't be worked out, and why.</summary>
    public static RtpValue NotYet(string missing, double? reference = null) => new(null, null, reference, null, missing);
}

/// <summary>Chronic load on one day, for the rebuilding curve.</summary>
public sealed record ChronicPoint(DateOnly Date, double ChronicAu);

/// <summary>
/// Live values for the return-to-play criteria (brief §4.7). Every target is a % of the athlete's own pre-injury value,
/// never a squad norm (notes §11; Taberner et al. 2019, control → chaos). Exposure only counts sessions after the injury
/// day, within the last <see cref="AnalyticsConfig.RtpExposureWindowDays"/> days, so a sprint from before the injury can
/// never tick a box. The values are context for staff: moving a player on is always a human, shared decision.
/// </summary>
public static class RtpCriteria
{
    /// <summary>Match demand is per 90 minutes of play.</summary>
    private const double MinutesPer90 = 90.0;

    /// <summary>Sessions that count as exposure: after the injury day and within the window ending today.</summary>
    private static IEnumerable<RtpSessionInput> Exposure(IEnumerable<RtpSessionInput> sessions, DateOnly injuryDate, DateOnly asOf, AnalyticsConfig config)
    {
        var from = asOf.AddDays(-(config.RtpExposureWindowDays - 1));
        return sessions.Where(s => s.Date > injuryDate && s.Date >= from && s.Date <= asOf);
    }

    /// <summary>
    /// Max speed % = highest peak speed in an exposure session ÷ the athlete's baseline maximal sprint speed (the last
    /// completed MSS test on or before the injury) × 100.
    /// </summary>
    /// <param name="sessions">The athlete's GPS sessions.</param>
    /// <param name="baselineMssMs">Baseline maximal sprint speed (m/s), or null if never tested before the injury.</param>
    /// <param name="injuryDate">Date of injury.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Exposure window.</param>
    public static RtpValue MaxSpeedPctOfMss(IEnumerable<RtpSessionInput> sessions, double? baselineMssMs, DateOnly injuryDate, DateOnly asOf, AnalyticsConfig config)
    {
        if (baselineMssMs is not > 0)
        {
            return RtpValue.NotYet("no maximal sprint speed test before the injury");
        }
        var best = Exposure(sessions, injuryDate, asOf, config).OrderByDescending(s => s.MaxSpeedMs).FirstOrDefault();
        return best is null
            ? RtpValue.NotYet($"no GPS session in the last {config.RtpExposureWindowDays} days since the injury", baselineMssMs)
            : new RtpValue(best.MaxSpeedMs / baselineMssMs.Value * 100, best.MaxSpeedMs, baselineMssMs, best.Date, null);
    }

    /// <summary>
    /// HSR % of match demand = highest single-session HSR distance in an exposure session ÷ the athlete's own match demand
    /// × 100. Match demand = mean HSR per 90 minutes (HSR × 90 ÷ minutes played) of their last
    /// <see cref="AnalyticsConfig.RtpMatchDemandMatches"/> full matches (≥ <see cref="AnalyticsConfig.RtpFullMatchMinMinutes"/>
    /// min) before the injury, so a 76- and a 96-minute match count alike. With no full match before the injury, the last
    /// matches of ≥ <see cref="AnalyticsConfig.RtpFallbackMatchMinMinutes"/> min are used instead, and the value says so.
    /// </summary>
    /// <param name="sessions">The athlete's GPS sessions.</param>
    /// <param name="injuryDate">Date of injury.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Window, match count and full-match minutes.</param>
    public static RtpValue HsrPctOfMatchDemand(IEnumerable<RtpSessionInput> sessions, DateOnly injuryDate, DateOnly asOf, AnalyticsConfig config)
    {
        var list = sessions.ToList();
        List<RtpSessionInput> LastMatches(int minMinutes) => list.Where(s => s.IsMatch && s.Date < injuryDate && s.MinutesPlayed >= minMinutes)
            .OrderBy(s => s.Date).TakeLast(config.RtpMatchDemandMatches).ToList();
        var matches = LastMatches(config.RtpFullMatchMinMinutes);
        string? basis = null;
        if (matches.Count == 0)
        {
            matches = LastMatches(config.RtpFallbackMatchMinMinutes);
            basis = $"No full match (≥ {config.RtpFullMatchMinMinutes} min) before the injury: match demand from {matches.Count} match(es) of ≥ {config.RtpFallbackMatchMinMinutes} min, scaled per 90.";
        }
        if (matches.Count == 0)
        {
            return RtpValue.NotYet($"no match of ≥ {config.RtpFallbackMatchMinMinutes} min before the injury to set the match demand");
        }
        double demandM = Stats.Mean([.. matches.Select(m => m.HsrDistanceM * MinutesPer90 / m.MinutesPlayed)]);
        if (demandM <= 0)
        {
            return RtpValue.NotYet("no high-speed running in the pre-injury matches");
        }
        var best = Exposure(list, injuryDate, asOf, config).OrderByDescending(s => s.HsrDistanceM).FirstOrDefault();
        return best is null
            ? RtpValue.NotYet($"no GPS session in the last {config.RtpExposureWindowDays} days since the injury", demandM)
            : new RtpValue(best.HsrDistanceM / demandM * 100, best.HsrDistanceM, demandM, best.Date, null, basis);
    }

    /// <summary>
    /// Chronic load % = chronic EWMA today ÷ chronic EWMA on the day before the injury × 100 (EWMA N = 28, Williams et
    /// al. 2017, over the same daily sRPE series as the load view). Needs a full chronic window before the injury.
    /// </summary>
    /// <param name="daily">Daily loads, rest days as 0, in date order up to today.</param>
    /// <param name="injuryDate">Date of injury.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Chronic window.</param>
    public static RtpValue ChronicLoadPctOfPreInjury(IReadOnlyList<DailyLoad> daily, DateOnly injuryDate, DateOnly asOf, AnalyticsConfig config)
    {
        var chronic = ChronicByDate(daily, config);
        var dayBefore = injuryDate.AddDays(-1);
        if (!chronic.TryGetValue(dayBefore, out double before))
        {
            return RtpValue.NotYet($"needs {config.ChronicWindowDays} days of load before the injury");
        }
        if (before <= 0)
        {
            return RtpValue.NotYet("no training load before the injury");
        }
        return chronic.TryGetValue(asOf, out double now)
            ? new RtpValue(now / before * 100, now, before, asOf, null)
            : RtpValue.NotYet("no load data up to today", before);
    }

    /// <summary>Chronic EWMA from <paramref name="from"/> to today: the rebuilding curve on the RTP card.</summary>
    /// <param name="daily">Daily loads, rest days as 0, in date order.</param>
    /// <param name="from">First day of the curve.</param>
    /// <param name="config">Chronic window.</param>
    public static IReadOnlyList<ChronicPoint> ChronicCurve(IReadOnlyList<DailyLoad> daily, DateOnly from, AnalyticsConfig config) =>
        [.. ChronicByDate(daily, config).Where(p => p.Key >= from).OrderBy(p => p.Key).Select(p => new ChronicPoint(p.Key, p.Value))];

    /// <summary>
    /// CMJ % = latest test since the injury ÷ the mean of the last <see cref="AnalyticsConfig.CmjRtpReferenceTests"/>
    /// tests before it × 100 (Claudino et al. 2017: averaged heights; notes §6). Each test is already the mean of the best
    /// 2 of 3 jumps.
    /// </summary>
    /// <param name="tests">The athlete's CMJ tests.</param>
    /// <param name="injuryDate">Date of injury.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Reference test count.</param>
    public static RtpValue CmjPctOfPreInjury(IReadOnlyList<CmjTestInput> tests, DateOnly injuryDate, DateOnly asOf, AnalyticsConfig config)
    {
        var before = tests.Where(t => t.Date < injuryDate).OrderBy(t => t.Date).TakeLast(config.CmjRtpReferenceTests).ToList();
        if (before.Count == 0)
        {
            return RtpValue.NotYet("no jump test before the injury");
        }
        double reference = Stats.Mean([.. before.Select(t => t.JumpHeightCm)]);
        var latest = tests.Where(t => t.Date > injuryDate && t.Date <= asOf).OrderBy(t => t.Date).LastOrDefault();
        return latest is null
            ? RtpValue.NotYet("no jump test since the injury", reference)
            : new RtpValue(CmjChange.PercentOfPreInjury(tests, injuryDate, asOf, config), latest.JumpHeightCm, reference, latest.Date, null);
    }

    private static Dictionary<DateOnly, double> ChronicByDate(IReadOnlyList<DailyLoad> daily, AnalyticsConfig config)
    {
        var series = Ewma.Series([.. daily.Select(d => d.LoadAu)], config.ChronicWindowDays);
        var result = new Dictionary<DateOnly, double>();
        for (int i = 0; i < daily.Count; i++)
        {
            if (series[i] is { } value)
            {
                result[daily[i].Date] = value;
            }
        }
        return result;
    }
}
