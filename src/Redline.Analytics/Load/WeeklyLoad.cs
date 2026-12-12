namespace Redline.Analytics.Load;

/// <summary>Week-on-week change in load (the measure coaches find most intuitive).</summary>
/// <param name="Availability">Whether the change can be shown.</param>
/// <param name="ThisWeekAu">Load over the last 7 days (AU).</param>
/// <param name="PreviousWeekAu">Load over the 7 days before that (AU).</param>
/// <param name="ChangePct">(this − previous) / previous × 100.</param>
/// <param name="History">Days of history vs the 14 needed.</param>
public sealed record WeekChangeResult(
    MetricAvailability Availability,
    double ThisWeekAu,
    double? PreviousWeekAu,
    double? ChangePct,
    HistoryProgress History);

/// <summary>Training monotony and strain for the last 7 days.</summary>
/// <param name="Availability">Whether monotony can be shown ("n/a" when all 7 days are identical).</param>
/// <param name="WeeklyLoadAu">Σ daily load over the last 7 days (AU).</param>
/// <param name="MeanDailyAu">Mean daily load (AU).</param>
/// <param name="SdDailyAu">Sample SD of daily load (AU).</param>
/// <param name="Monotony">Mean / SD.</param>
/// <param name="StrainAu">Weekly load × monotony (AU).</param>
/// <param name="History">Days of history vs the 7 needed.</param>
public sealed record MonotonyResult(
    MetricAvailability Availability,
    double WeeklyLoadAu,
    double MeanDailyAu,
    double? SdDailyAu,
    double? Monotony,
    double? StrainAu,
    HistoryProgress History);

/// <summary>Weekly load metrics over calendar days (rest days count as 0).</summary>
public static class WeeklyLoad
{
    private const int Week = 7;

    /// <summary>
    /// week_change_% = (load of the last 7 days − load of the 7 days before) / load of the 7 days before × 100.
    /// Needs 14 days of history; "n/a" when the previous week's load is 0.
    /// </summary>
    /// <param name="daily">Daily loads in date order, ending today.</param>
    public static WeekChangeResult WeekChange(IReadOnlyList<DailyLoad> daily)
    {
        var history = new HistoryProgress(daily.Count, 2 * Week, "days");
        double thisWeek = daily.TakeLast(Week).Sum(d => d.LoadAu);
        if (!history.IsMet)
        {
            return new WeekChangeResult(MetricAvailability.BuildingBaseline, thisWeek, null, null, history);
        }
        double previousWeek = daily.SkipLast(Week).TakeLast(Week).Sum(d => d.LoadAu);
        if (previousWeek <= 0)
        {
            return new WeekChangeResult(MetricAvailability.NotApplicable, thisWeek, previousWeek, null, history);
        }
        double changePct = (thisWeek - previousWeek) / previousWeek * 100;
        return new WeekChangeResult(MetricAvailability.Available, thisWeek, previousWeek, changePct, history);
    }

    /// <summary>
    /// Over the last 7 calendar days, rest days included as 0 (Foster 1998, Med Sci Sports Exerc 30(7):1164–1168):
    ///   monotony = mean(daily load) / SD(daily load)     (sample SD, n − 1)
    ///   strain   = weekly load × monotony
    /// SD = 0 (seven identical days) → "n/a", never Infinity. The "monotony &gt; 2.0" cut-off is a practitioner heuristic.
    /// </summary>
    /// <param name="daily">Daily loads in date order, ending today.</param>
    public static MonotonyResult MonotonyAndStrain(IReadOnlyList<DailyLoad> daily)
    {
        var history = new HistoryProgress(daily.Count, Week, "days");
        var week = daily.TakeLast(Week).Select(d => d.LoadAu).ToList();
        double weekly = week.Sum();
        if (!history.IsMet)
        {
            double partialMean = week.Count > 0 ? Stats.Mean(week) : 0;
            return new MonotonyResult(MetricAvailability.BuildingBaseline, weekly, partialMean, null, null, null, history);
        }

        double mean = Stats.Mean(week);
        double sd = Stats.SampleSd(week);
        if (sd == 0)
        {
            return new MonotonyResult(MetricAvailability.NotApplicable, weekly, mean, sd, null, null, history);
        }
        double monotony = mean / sd;
        return new MonotonyResult(MetricAvailability.Available, weekly, mean, sd, monotony, weekly * monotony, history);
    }
}
