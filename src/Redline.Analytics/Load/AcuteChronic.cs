namespace Redline.Analytics.Load;

/// <summary>How the acute:chronic ratio was computed. Always shown next to the value (thresholds don't transfer between methods).</summary>
public enum AcwrMethod
{
    /// <summary>EWMA acute (N = 7) / EWMA chronic (N = 28). Redline's default.</summary>
    Ewma,
    /// <summary>Last-7-day load / mean weekly load of weeks 2–4 before today (the acute week is excluded).</summary>
    UncoupledRolling,
}

/// <summary>Neutral context bands for the EWMA ratio. They describe the number, they never say "safe" or "risk".</summary>
public enum AcwrBand
{
    /// <summary>Below 0.8: load well below what the athlete is used to.</summary>
    BelowTypical,
    /// <summary>0.8–1.3: the typical range (neutral, not "safe").</summary>
    Typical,
    /// <summary>Above 1.3 but not above 1.5.</summary>
    AboveTypical,
    /// <summary>Above 1.5: "rapid increase — review".</summary>
    RapidIncrease,
}

/// <summary>An acute:chronic load result. <see cref="Ratio"/> is null unless <see cref="Availability"/> is Available.</summary>
/// <param name="Method">Calculation method (show it next to the value).</param>
/// <param name="Availability">Whether the ratio can be shown.</param>
/// <param name="AcuteAu">EWMA: acute load (AU/day). Uncoupled: last-7-day load (AU/week).</param>
/// <param name="ChronicAu">EWMA: chronic load (AU/day). Uncoupled: mean weekly load of weeks 2–4 (AU/week).</param>
/// <param name="Ratio">Acute / chronic.</param>
/// <param name="Band">Context band (EWMA only; null for the uncoupled view, which has no published band).</param>
/// <param name="History">Days of history vs the 28 needed.</param>
public sealed record AcwrResult(
    AcwrMethod Method,
    MetricAvailability Availability,
    double? AcuteAu,
    double? ChronicAu,
    double? Ratio,
    AcwrBand? Band,
    HistoryProgress History);

/// <summary>
/// "Acute vs chronic load" — never "injury risk". The ratio is contested (Impellizzeri et al. 2020; the AIS advises
/// against using it as an injury-risk indicator), so Redline shows it as context with the method named.
/// </summary>
public static class AcuteChronic
{
    /// <summary>
    /// ACWR (EWMA) = EWMA_acute(N = 7) / EWMA_chronic(N = 28), both on today (Williams et al. 2017).
    /// Suppressed until ≥ 28 days of history; "n/a" when chronic load is 0.
    /// </summary>
    /// <param name="daily">Daily loads from <see cref="DailyLoadSeries.Build"/>.</param>
    /// <param name="config">Windows and bands.</param>
    public static AcwrResult EwmaRatio(IReadOnlyList<DailyLoad> daily, AnalyticsConfig config)
    {
        var history = new HistoryProgress(daily.Count, config.MinChronicHistoryDays, "days");
        if (!history.IsMet)
        {
            return new AcwrResult(AcwrMethod.Ewma, MetricAvailability.BuildingBaseline, null, null, null, null, history);
        }

        var loads = daily.Select(d => d.LoadAu).ToList();
        double acute = Ewma.Series(loads, config.AcuteWindowDays)[^1]!.Value;
        double chronic = Ewma.Series(loads, config.ChronicWindowDays)[^1]!.Value;
        if (chronic <= 0)
        {
            return new AcwrResult(AcwrMethod.Ewma, MetricAvailability.NotApplicable, acute, chronic, null, null, history);
        }

        double ratio = acute / chronic;
        return new AcwrResult(AcwrMethod.Ewma, MetricAvailability.Available, acute, chronic, ratio, Classify(ratio, config), history);
    }

    /// <summary>
    /// Uncoupled rolling ACWR = acute 7-day load / mean weekly load of weeks 2–4 before today, so the acute week is
    /// not part of the chronic load (Lolli et al. 2019; Windt &amp; Gabbett 2019). Needs 28 days; "n/a" when chronic is 0.
    /// No context band: thresholds from the coupled/EWMA literature don't transfer.
    /// </summary>
    /// <param name="daily">Daily loads from <see cref="DailyLoadSeries.Build"/>.</param>
    /// <param name="config">History rule.</param>
    public static AcwrResult UncoupledRolling(IReadOnlyList<DailyLoad> daily, AnalyticsConfig config)
    {
        var history = new HistoryProgress(daily.Count, config.MinChronicHistoryDays, "days");
        if (!history.IsMet)
        {
            return new AcwrResult(AcwrMethod.UncoupledRolling, MetricAvailability.BuildingBaseline, null, null, null, null, history);
        }

        int n = daily.Count;
        double acuteWeek = daily.Skip(n - 7).Sum(d => d.LoadAu);           // days −6..0
        double weeksTwoToFour = daily.Skip(n - 28).Take(21).Sum(d => d.LoadAu); // days −27..−7
        double chronicWeekly = weeksTwoToFour / 3.0;
        if (chronicWeekly <= 0)
        {
            return new AcwrResult(AcwrMethod.UncoupledRolling, MetricAvailability.NotApplicable, acuteWeek, chronicWeekly, null, null, history);
        }
        return new AcwrResult(AcwrMethod.UncoupledRolling, MetricAvailability.Available, acuteWeek, chronicWeekly,
            acuteWeek / chronicWeekly, null, history);
    }

    /// <summary>
    /// Both ratios for every day of the series, for a chart: day i holds exactly what <see cref="EwmaRatio"/> and
    /// <see cref="UncoupledRolling"/> give for the days up to and including i (Williams et al. 2017; Lolli et al. 2019),
    /// null where they give no ratio. The averages are worked out once instead of again for each day.
    /// </summary>
    /// <param name="daily">Daily loads from <see cref="DailyLoadSeries.Build"/>.</param>
    /// <param name="config">Windows and history rule.</param>
    public static IReadOnlyList<(double? Ewma, double? Uncoupled)> RatioSeries(IReadOnlyList<DailyLoad> daily, AnalyticsConfig config)
    {
        var loads = daily.Select(d => d.LoadAu).ToList();
        var acute = Ewma.Series(loads, config.AcuteWindowDays);
        var chronic = Ewma.Series(loads, config.ChronicWindowDays);
        var ratios = new (double? Ewma, double? Uncoupled)[loads.Count];
        for (int day = 0; day < loads.Count; day++)
        {
            int history = day + 1;
            if (history < config.MinChronicHistoryDays)
            {
                continue; // still building the baseline: no ratio
            }
            double acuteWeek = Sum(loads, history - 7, 7);              // days −6..0
            double chronicWeekly = Sum(loads, history - 28, 21) / 3.0;  // days −27..−7
            ratios[day] = (chronic[day] > 0 ? acute[day] / chronic[day] : null, chronicWeekly > 0 ? acuteWeek / chronicWeekly : null);
        }
        return ratios;
    }

    private static double Sum(List<double> loads, int from, int count)
    {
        double sum = 0;
        for (int day = Math.Max(0, from); day < Math.Min(loads.Count, Math.Max(0, from) + count); day++)
        {
            sum += loads[day];
        }
        return sum;
    }

    /// <summary>
    /// What an uncoupled ratio U would read as a coupled 4-week rolling ratio: coupled = 4U / (U + 3)
    /// (research notes §2.3). U = 1.5 → 1.33; U = 2.0 → 1.60. Shown in the "why is this contested?" drawer.
    /// </summary>
    /// <param name="uncoupled">Uncoupled ratio U (≥ 0).</param>
    public static double CoupledFromUncoupled(double uncoupled) => 4 * uncoupled / (uncoupled + 3);

    /// <summary>Band for an EWMA ratio: &lt; 0.8 below, 0.8–1.3 typical, ≤ 1.5 above typical, &gt; 1.5 rapid increase (Gabbett 2016).</summary>
    /// <param name="ratio">EWMA acute:chronic ratio.</param>
    /// <param name="config">Band edges.</param>
    public static AcwrBand Classify(double ratio, AnalyticsConfig config)
    {
        if (ratio > config.AcwrReviewThreshold)
        {
            return AcwrBand.RapidIncrease;
        }
        if (ratio > config.AcwrTypicalRangeHigh)
        {
            return AcwrBand.AboveTypical;
        }
        return ratio >= config.AcwrTypicalRangeLow ? AcwrBand.Typical : AcwrBand.BelowTypical;
    }
}
