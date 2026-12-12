using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Wellness;

namespace Redline.Analytics.Readiness;

/// <summary>Everything the engine needs about one athlete. Built by the caller from stored data; the engine does no IO.</summary>
/// <param name="HistoryStart">First day of the athlete's history in this squad.</param>
/// <param name="Sessions">Session loads.</param>
/// <param name="Wellness">Wellness check-ins.</param>
/// <param name="Hrv">HRV readings.</param>
/// <param name="Cmj">CMJ tests.</param>
/// <param name="WellnessAndHrvConsented">Consent to HRV &amp; wellness data (POPIA s26 special personal information), as of the request.</param>
/// <param name="PerformanceConsented">Consent to GPS &amp; performance data (covers session RPE and jump tests), as of the request.</param>
public sealed record AthleteAnalyticsInput(
    DateOnly HistoryStart,
    IReadOnlyList<SessionLoadInput> Sessions,
    IReadOnlyList<WellnessAnswer> Wellness,
    IReadOnlyList<HrvReadingInput> Hrv,
    IReadOnlyList<CmjTestInput> Cmj,
    bool WellnessAndHrvConsented,
    bool PerformanceConsented = true);

/// <summary>One athlete's analysed day.</summary>
/// <param name="AsOf">The day analysed (inclusive, end of day).</param>
/// <param name="Load">Load metrics.</param>
/// <param name="Wellness">Wellness z-scores.</param>
/// <param name="Hrv">HRV trend.</param>
/// <param name="Cmj">CMJ change.</param>
/// <param name="Readiness">Status, flags and the index waterfall.</param>
public sealed record AthleteDaySnapshot(
    DateOnly AsOf,
    LoadSummary Load,
    WellnessResult Wellness,
    HrvResult Hrv,
    CmjResult Cmj,
    ReadinessResult Readiness);

/// <summary>Runs the whole engine for one athlete on one day. The same code path serves history and (later) the planner.</summary>
public static class AthleteDay
{
    /// <summary>Load → wellness → HRV → CMJ → readiness, all against the athlete's own history up to <paramref name="asOf"/>.</summary>
    /// <param name="input">The athlete's data.</param>
    /// <param name="asOf">Day to analyse (inclusive; never DateTime.Now inside the engine).</param>
    /// <param name="config">The squad's thresholds.</param>
    public static AthleteDaySnapshot Analyse(AthleteAnalyticsInput input, DateOnly asOf, AnalyticsConfig config)
    {
        var load = LoadAnalysis.Analyse(input.Sessions, input.HistoryStart, asOf, config, input.PerformanceConsented);
        var wellness = WellnessScores.Compute(input.Wellness, asOf, config, input.WellnessAndHrvConsented);
        var hrv = HrvTrend.Compute(input.Hrv, asOf, input.HistoryStart, config, input.WellnessAndHrvConsented);
        var cmj = CmjChange.Compute(input.Cmj, asOf, config, input.PerformanceConsented);
        var readiness = ReadinessEngine.Assess(wellness, hrv, cmj, load, config);
        return new AthleteDaySnapshot(asOf, load, wellness, hrv, cmj, readiness);
    }
}
