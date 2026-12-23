namespace Redline.Analytics.Load;

/// <summary>Which load-context flag is raised.</summary>
public enum LoadFlagKind
{
    /// <summary>EWMA acute:chronic ratio above the review marker (1.5).</summary>
    RapidIncrease,
    /// <summary>Week-on-week load change above the configured percentage (15%).</summary>
    WeekChange,
    /// <summary>Monotony above the practitioner heuristic (2.0).</summary>
    Monotony,
}

/// <summary>A load-context flag: adds a "load" badge and a reason, but never changes the readiness status on its own.</summary>
/// <param name="Kind">Which flag.</param>
/// <param name="Value">Today's value (ratio, % or monotony).</param>
/// <param name="Threshold">The configured threshold it exceeded.</param>
public sealed record LoadFlag(LoadFlagKind Kind, double Value, double Threshold);

/// <summary>Everything Redline knows about one athlete's internal load today.</summary>
/// <param name="Daily">The daily load series (history start → today).</param>
/// <param name="AcwrEwma">Acute vs chronic load, EWMA (default view).</param>
/// <param name="AcwrUncoupled">Acute vs chronic load, uncoupled rolling (toggle).</param>
/// <param name="WeekChange">Week-on-week change.</param>
/// <param name="Monotony">Monotony and strain.</param>
/// <param name="RpeCompliancePct">% of sessions in the chronic window with an RPE (100 when there were no sessions).</param>
/// <param name="IsLowCompliance">True when ratios should be greyed out because too many RPEs are missing.</param>
/// <param name="Flags">Active load-context flags.</param>
public sealed record LoadSummary(
    IReadOnlyList<DailyLoad> Daily,
    AcwrResult AcwrEwma,
    AcwrResult AcwrUncoupled,
    WeekChangeResult WeekChange,
    MonotonyResult Monotony,
    double RpeCompliancePct,
    bool IsLowCompliance,
    IReadOnlyList<LoadFlag> Flags);

/// <summary>Runs every load metric for one athlete on one day.</summary>
public static class LoadAnalysis
{
    /// <summary>
    /// Builds the daily series, then: ACWR (EWMA and uncoupled), week change, monotony/strain, RPE compliance over the
    /// chronic window, and the load-context flags. No flag is raised from greyed-out (low-compliance) ratios.
    /// </summary>
    /// <param name="sessions">The athlete's sessions.</param>
    /// <param name="historyStart">First day of history (e.g. the day the athlete joined).</param>
    /// <param name="asOf">Today, inclusive (end of day).</param>
    /// <param name="config">Thresholds.</param>
    /// <param name="consented">False when GPS &amp; performance consent (which covers session RPE) is not active today:
    /// every load metric then reads NotConsented and no flag is raised.</param>
    public static LoadSummary Analyse(IEnumerable<SessionLoadInput> sessions, DateOnly historyStart, DateOnly asOf, AnalyticsConfig config, bool consented)
    {
        if (!consented)
        {
            return NotConsented(config);
        }
        return Analyse(DailyLoadSeries.Build(sessions, historyStart, asOf, config), config);
    }

    /// <summary>
    /// The same analysis from a daily series that is already built, as of its last day. A day's load never depends on later
    /// days, so the first days of a longer series are exactly the series as it stood then: the planner builds one series
    /// and analyses each day of it.
    /// </summary>
    /// <param name="daily">Daily loads from <see cref="DailyLoadSeries.Build"/>, ending on the day to analyse.</param>
    /// <param name="config">Thresholds.</param>
    public static LoadSummary Analyse(IReadOnlyList<DailyLoad> daily, AnalyticsConfig config)
    {
        var ewma = AcuteChronic.EwmaRatio(daily, config);
        var uncoupled = AcuteChronic.UncoupledRolling(daily, config);
        var weekChange = WeeklyLoad.WeekChange(daily);
        var monotony = WeeklyLoad.MonotonyAndStrain(daily);

        var window = daily.TakeLast(config.ChronicWindowDays).ToList();
        int rated = window.Sum(d => d.RatedSessions);
        int imputed = window.Sum(d => d.ImputedSessions);
        double compliancePct = rated + imputed == 0 ? 100 : rated * 100.0 / (rated + imputed);
        bool lowCompliance = compliancePct < config.MinRpeCompliancePct;

        var flags = new List<LoadFlag>();
        if (!lowCompliance && ewma.Ratio is double ratio && ratio > config.AcwrReviewThreshold)
        {
            flags.Add(new LoadFlag(LoadFlagKind.RapidIncrease, ratio, config.AcwrReviewThreshold));
        }
        if (!lowCompliance && weekChange.ChangePct is double change && change > config.WeekChangeReviewPct)
        {
            flags.Add(new LoadFlag(LoadFlagKind.WeekChange, change, config.WeekChangeReviewPct));
        }
        if (!lowCompliance && monotony.Monotony is double mono && mono > config.MonotonyHeuristicThreshold)
        {
            flags.Add(new LoadFlag(LoadFlagKind.Monotony, mono, config.MonotonyHeuristicThreshold));
        }

        return new LoadSummary(daily, ewma, uncoupled, weekChange, monotony, compliancePct, lowCompliance, flags);
    }

    private static LoadSummary NotConsented(AnalyticsConfig config)
    {
        var none = MetricAvailability.NotConsented;
        var history = new HistoryProgress(0, config.MinChronicHistoryDays, "days");
        return new LoadSummary(
            [],
            new AcwrResult(AcwrMethod.Ewma, none, null, null, null, null, history),
            new AcwrResult(AcwrMethod.UncoupledRolling, none, null, null, null, null, history),
            new WeekChangeResult(none, 0, null, null, new HistoryProgress(0, 14, "days")),
            new MonotonyResult(none, 0, 0, null, null, null, new HistoryProgress(0, 7, "days")),
            100,
            false,
            []);
    }
}
