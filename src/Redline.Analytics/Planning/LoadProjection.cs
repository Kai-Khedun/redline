using Redline.Analytics.Load;

namespace Redline.Analytics.Planning;

/// <summary>One planned session for one athlete.</summary>
/// <param name="Date">Day (after today).</param>
/// <param name="TemplateKey">Which template it came from.</param>
/// <param name="DurationMin">Planned duration (min); 0 = a day off.</param>
/// <param name="Rpe">Expected CR-10 rating.</param>
public sealed record PlannedSessionInput(DateOnly Date, string TemplateKey, int DurationMin, int Rpe)
{
    /// <summary>Expected sRPE load (AU) = RPE × duration.</summary>
    public int LoadAu => DurationMin > 0 ? SessionRpe.Load(Rpe, DurationMin) : 0;
}

/// <summary>One day of a projection: a real past day or a planned one, with the metrics as of that day.</summary>
/// <param name="Date">Day.</param>
/// <param name="IsPlanned">True for days after today.</param>
/// <param name="TemplateKey">Planned template (planned days only).</param>
/// <param name="LoadAu">Daily load (AU): actual for past days, expected for planned days.</param>
/// <param name="AcuteEwmaAu">Acute EWMA (N = 7) at the end of the day, or null before 28 days of history.</param>
/// <param name="ChronicEwmaAu">Chronic EWMA (N = 28), or null before 28 days of history.</param>
/// <param name="AcwrEwma">Acute vs chronic (EWMA), or null.</param>
/// <param name="Band">EWMA context band, or null.</param>
/// <param name="AcwrUncoupled">Uncoupled rolling ratio, or null.</param>
/// <param name="WeekChangePct">Last 7 days vs the 7 before (%), or null.</param>
/// <param name="Monotony">Monotony over the last 7 days, or null (SD = 0).</param>
/// <param name="StrainAu">Strain over the last 7 days, or null.</param>
/// <param name="Flags">Load-context flags on that day (none while ratios are greyed out for low RPE compliance).</param>
public sealed record ProjectedDay(
    DateOnly Date,
    bool IsPlanned,
    string? TemplateKey,
    double LoadAu,
    double? AcuteEwmaAu,
    double? ChronicEwmaAu,
    double? AcwrEwma,
    AcwrBand? Band,
    double? AcwrUncoupled,
    double? WeekChangePct,
    double? Monotony,
    double? StrainAu,
    IReadOnlyList<LoadFlag> Flags);

/// <summary>A projection for one athlete.</summary>
/// <param name="Availability">NotConsented when GPS &amp; performance consent isn't active: nothing is projected.</param>
/// <param name="Days">The last shown days of history followed by every planned day.</param>
/// <param name="FlaggedPlannedDays">Planned days with at least one load-context flag (any kind).</param>
/// <param name="AboveTypicalPlannedDays">Planned days with the EWMA ratio above the typical range: the planner's highlight (brief §4.4: projections that leave the context band).</param>
/// <param name="RapidIncreasePlannedDays">Planned days above the review marker (the rapid-increase flag).</param>
/// <param name="BelowTypicalPlannedDays">Planned days with the EWMA ratio below the typical range (under-loading).</param>
/// <param name="PeakAcwrEwma">Highest EWMA ratio on a planned day, or null.</param>
/// <param name="PlannedLoadAu">Total expected load of the plan (AU).</param>
/// <param name="ChronicHistory">Days of history at the end of the plan vs the 28 needed for chronic load.</param>
public sealed record LoadProjectionResult(
    MetricAvailability Availability,
    IReadOnlyList<ProjectedDay> Days,
    int FlaggedPlannedDays,
    int AboveTypicalPlannedDays,
    int RapidIncreasePlannedDays,
    int BelowTypicalPlannedDays,
    double? PeakAcwrEwma,
    double PlannedLoadAu,
    HistoryProgress ChronicHistory);

/// <summary>
/// The What-If projection (brief §4.4). It uses the same code path as today's numbers: each planned session becomes an
/// ordinary session input (duration × expected RPE), and the same <see cref="LoadAnalysis"/> runs on every day of the
/// projection exactly as it does for Player 360. So a projection for a plan that matches what really happened equals
/// the historical analysis day for day.
/// </summary>
public static class LoadProjection
{
    /// <summary>Projects one athlete's load metrics over the plan, day by day, with the historical code path.</summary>
    /// <param name="history">The athlete's real sessions.</param>
    /// <param name="historyStart">First day of the athlete's history.</param>
    /// <param name="asOf">Today (inclusive); planned sessions must be after it.</param>
    /// <param name="plan">Planned sessions (a 0-minute entry is a day off).</param>
    /// <param name="config">Thresholds.</param>
    /// <param name="consented">GPS &amp; performance consent (covers session RPE) is active.</param>
    /// <param name="historyDaysShown">How many past days (today included) to return before the plan.</param>
    public static LoadProjectionResult Project(
        IReadOnlyList<SessionLoadInput> history,
        DateOnly historyStart,
        DateOnly asOf,
        IReadOnlyList<PlannedSessionInput> plan,
        AnalyticsConfig config,
        bool consented,
        int historyDaysShown = 21)
    {
        if (plan.Any(p => p.Date <= asOf))
        {
            throw new ArgumentException("Planned sessions must be after today.", nameof(plan));
        }
        var lastDay = plan.Count == 0 ? asOf : plan.Max(p => p.Date);
        var chronicHistory = new HistoryProgress(Math.Max(0, lastDay.DayNumber - historyStart.DayNumber + 1), config.MinChronicHistoryDays, "days");
        if (!consented)
        {
            return new LoadProjectionResult(MetricAvailability.NotConsented, [], 0, 0, 0, 0, null, 0, chronicHistory);
        }

        // From here on a planned session is just a session: same daily series, same EWMA, same flags.
        var sessions = history
            .Concat(plan.Where(p => p.DurationMin > 0).Select(p => new SessionLoadInput(p.Date, p.DurationMin, p.Rpe)))
            .ToList();
        var templateByDay = plan.GroupBy(p => p.Date).ToDictionary(g => g.Key, g => g.Last().TemplateKey);

        var daily = DailyLoadSeries.Build(sessions, historyStart, lastDay, config);
        var days = new List<ProjectedDay>();
        var first = asOf.AddDays(1 - historyDaysShown) < historyStart ? historyStart : asOf.AddDays(1 - historyDaysShown);
        for (var date = first; date <= lastDay; date = date.AddDays(1))
        {
            var day = LoadAnalysis.Analyse([.. daily.TakeWhile(d => d.Date <= date)], config);
            days.Add(new ProjectedDay(
                date,
                date > asOf,
                date > asOf ? templateByDay.GetValueOrDefault(date) : null,
                day.Daily.Count > 0 ? day.Daily[^1].LoadAu : 0,
                day.AcwrEwma.AcuteAu,
                day.AcwrEwma.ChronicAu,
                day.AcwrEwma.Ratio,
                day.AcwrEwma.Band,
                day.AcwrUncoupled.Ratio,
                day.WeekChange.ChangePct,
                day.Monotony.Monotony,
                day.Monotony.StrainAu,
                day.Flags));
        }

        var planned = days.Where(d => d.IsPlanned).ToList();
        return new LoadProjectionResult(
            MetricAvailability.Available,
            days,
            planned.Count(d => d.Flags.Count > 0),
            planned.Count(d => d.Band is AcwrBand.AboveTypical or AcwrBand.RapidIncrease),
            planned.Count(d => d.Flags.Any(f => f.Kind == LoadFlagKind.RapidIncrease)),
            planned.Count(d => d.Band is AcwrBand.BelowTypical),
            planned.Select(d => d.AcwrEwma).Where(r => r is not null).DefaultIfEmpty(null).Max(),
            plan.Sum(p => p.LoadAu),
            chronicHistory);
    }
}
