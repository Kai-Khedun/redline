namespace Redline.Analytics.Hrv;

/// <summary>One morning HRV reading (seated, 1–5 min, on waking).</summary>
/// <param name="Date">Reading date.</param>
/// <param name="LnRmssd">ln(RMSSD in ms).</param>
/// <param name="RestingHr">Resting heart rate (bpm), if recorded.</param>
public sealed record HrvReadingInput(DateOnly Date, double LnRmssd, int? RestingHr);

/// <summary>Where the 7-day trend sits relative to the athlete's normal band.</summary>
public enum HrvBandPosition
{
    /// <summary>Below the band: a meaningful drop. Interpret with context and resting HR.</summary>
    Below,
    /// <summary>Inside the band.</summary>
    Within,
    /// <summary>Above the band: "above normal range: check context". Not automatically good (parasympathetic saturation).</summary>
    Above,
}

/// <summary>HRV trend versus the athlete's own normal band.</summary>
/// <param name="Availability">Whether the trend can be shown.</param>
/// <param name="RollingValues">Values in the 7-day window vs the 3 needed.</param>
/// <param name="BaselineValues">Values in the 60-day window vs the 28 needed.</param>
/// <param name="Rolling7">7-day mean lnRMSSD.</param>
/// <param name="Baseline60">60-day mean lnRMSSD.</param>
/// <param name="Cv60Pct">Within-athlete CV over 60 days, %.</param>
/// <param name="SwcPct">SWC% = 0.5 × CV60.</param>
/// <param name="BandLower">base60 × (1 − SWC%/100).</param>
/// <param name="BandUpper">base60 × (1 + SWC%/100).</param>
/// <param name="Position">Rolling7 vs the band.</param>
/// <param name="DeviationSwc">(Rolling7 − base60) / SWC in ln units; outside the band ⇔ |value| &gt; 1.</param>
/// <param name="IsProvisional">True while the athlete has less than 60 days of history.</param>
/// <param name="RestingHr7">7-day mean resting HR (context: ↓HRV + ↑HR = accumulated-fatigue pattern).</param>
/// <param name="RestingHr60">60-day mean resting HR.</param>
public sealed record HrvResult(
    MetricAvailability Availability,
    HistoryProgress RollingValues,
    HistoryProgress BaselineValues,
    double? Rolling7,
    double? Baseline60,
    double? Cv60Pct,
    double? SwcPct,
    double? BandLower,
    double? BandUpper,
    HrvBandPosition? Position,
    double? DeviationSwc,
    bool IsProvisional,
    double? RestingHr7,
    double? RestingHr60);

/// <summary>
/// AIS HRV best-practice method (AIS HRV Best Practice Guidelines 2023; Plews' 7-day rolling averages; Buchheit 2014).
/// Never flags on a single day: the trend needs at least 3 values in 7 days.
/// </summary>
public static class HrvTrend
{
    /// <summary>
    ///   roll7  = mean(lnRMSSD over the last 7 days), needs ≥ 3 values
    ///   base60 = mean(lnRMSSD over the last 60 days), needs ≥ 28 values ("provisional" until 60 days of history)
    ///   CV60   = SD60 / base60 × 100   (sample SD)
    ///   SWC%   = 0.5 × CV60
    ///   band   = [base60 × (1 − SWC%/100), base60 × (1 + SWC%/100)]
    /// The %→ln-unit conversion of the band is our implementation (the AIS guide doesn't spell it out).
    /// </summary>
    /// <param name="readings">All the athlete's readings.</param>
    /// <param name="asOf">Today (inclusive).</param>
    /// <param name="historyStart">First day of the athlete's history (for "provisional").</param>
    /// <param name="config">Windows and SWC fraction.</param>
    /// <param name="consented">False when the athlete has not consented to HRV &amp; wellness data.</param>
    public static HrvResult Compute(IEnumerable<HrvReadingInput> readings, DateOnly asOf, DateOnly historyStart, AnalyticsConfig config, bool consented = true)
    {
        var all = readings.Where(r => r.Date <= asOf).ToList();
        var last7 = all.Where(r => r.Date > asOf.AddDays(-config.HrvRollingDays)).ToList();
        var last60 = all.Where(r => r.Date > asOf.AddDays(-config.HrvBaselineDays)).ToList();
        var rolling = new HistoryProgress(last7.Count, config.HrvMinValuesInRollingWindow, "values");
        var baseline = new HistoryProgress(last60.Count, config.HrvMinBaselineValues, "values");
        bool provisional = asOf.DayNumber - historyStart.DayNumber + 1 < config.HrvBaselineDays;

        HrvResult Empty(MetricAvailability availability) =>
            new(availability, rolling, baseline, null, null, null, null, null, null, null, null, provisional, null, null);

        if (!consented)
        {
            return Empty(MetricAvailability.NotConsented);
        }
        if (!baseline.IsMet)
        {
            return Empty(MetricAvailability.BuildingBaseline);
        }
        if (!rolling.IsMet)
        {
            return Empty(MetricAvailability.NoRecentData);
        }

        double roll7 = Stats.Mean([.. last7.Select(r => r.LnRmssd)]);
        var baseValues = last60.Select(r => r.LnRmssd).ToList();
        double base60 = Stats.Mean(baseValues);
        double cv60Pct = Stats.SampleSd(baseValues) / base60 * 100;
        double swcPct = config.HrvSwcFractionOfCv * cv60Pct;
        double lower = base60 * (1 - swcPct / 100);
        double upper = base60 * (1 + swcPct / 100);
        double swcLn = base60 * swcPct / 100;

        var position = roll7 < lower ? HrvBandPosition.Below : roll7 > upper ? HrvBandPosition.Above : HrvBandPosition.Within;
        double? deviation = swcLn > 0 ? (roll7 - base60) / swcLn : null;
        var availability = swcLn > 0 ? MetricAvailability.Available : MetricAvailability.NotApplicable;

        double? hr7 = MeanRestingHr(last7);
        double? hr60 = MeanRestingHr(last60);
        return new HrvResult(availability, rolling, baseline, roll7, base60, cv60Pct, swcPct, lower, upper,
            position, deviation, provisional, hr7, hr60);
    }

    private static double? MeanRestingHr(IEnumerable<HrvReadingInput> readings)
    {
        var values = readings.Where(r => r.RestingHr is not null).Select(r => (double)r.RestingHr!.Value).ToList();
        return values.Count > 0 ? Stats.Mean(values) : null;
    }
}
