namespace Redline.Analytics.Wellness;

/// <summary>The five McLean-style wellness items.</summary>
public enum WellnessItem
{
    /// <summary>Fatigue (5 = very fresh).</summary>
    Fatigue,
    /// <summary>Sleep quality (5 = very restful).</summary>
    Sleep,
    /// <summary>Muscle soreness (5 = feeling great).</summary>
    Soreness,
    /// <summary>Stress (5 = very relaxed).</summary>
    Stress,
    /// <summary>Mood (5 = very positive).</summary>
    Mood,
}

/// <summary>Direction of a questionnaire scale.</summary>
public enum ScaleDirection
{
    /// <summary>McLean 1–5 (Redline default): higher = better.</summary>
    HigherIsBetter,
    /// <summary>Hooper 1–7: higher = worse, so z is sign-flipped.</summary>
    HigherIsWorse,
}

/// <summary>One morning check-in.</summary>
/// <param name="Date">Check-in date.</param>
/// <param name="Fatigue">Fatigue answer.</param>
/// <param name="Sleep">Sleep-quality answer.</param>
/// <param name="Soreness">Muscle-soreness answer.</param>
/// <param name="Stress">Stress answer.</param>
/// <param name="Mood">Mood answer.</param>
public sealed record WellnessAnswer(DateOnly Date, int Fatigue, int Sleep, int Soreness, int Stress, int Mood)
{
    /// <summary>The raw answer for one item.</summary>
    /// <param name="item">Which item.</param>
    public int Get(WellnessItem item) => item switch
    {
        WellnessItem.Fatigue => Fatigue,
        WellnessItem.Sleep => Sleep,
        WellnessItem.Soreness => Soreness,
        WellnessItem.Stress => Stress,
        _ => Mood,
    };
}

/// <summary>Today's z-score for one item. Always shown next to the raw answer.</summary>
/// <param name="Item">Which item.</param>
/// <param name="Raw">Today's answer.</param>
/// <param name="BaselineMean">Mean of the athlete's own previous 28 days.</param>
/// <param name="BaselineSd">Sample SD of those answers.</param>
/// <param name="SdUsed">max(SD, SD floor 0.3).</param>
/// <param name="Z">(raw − mean) / SdUsed; negative = worse than usual.</param>
public sealed record WellnessItemScore(WellnessItem Item, int Raw, double BaselineMean, double BaselineSd, double SdUsed, double Z);

/// <summary>Wellness versus the athlete's own baseline.</summary>
/// <param name="Availability">Whether z-scores can be shown.</param>
/// <param name="Baseline">Baseline entries vs the 14 needed ("building baseline (n/14)").</param>
/// <param name="Items">Per-item scores (empty unless Available).</param>
/// <param name="WellnessZ">Mean of the item z-scores; negative = worse than usual.</param>
public sealed record WellnessResult(
    MetricAvailability Availability,
    HistoryProgress Baseline,
    IReadOnlyList<WellnessItemScore> Items,
    double? WellnessZ);

/// <summary>Within-athlete wellness z-scores (McLean et al. 2010 items; Flatt et al. 2018 within-person z).</summary>
public static class WellnessScores
{
    /// <summary>
    ///   baseline_i = the athlete's own answers for item i over the previous 28 days, EXCLUDING today; needs n ≥ 14.
    ///   z_i        = (x_i,today − mean(baseline_i)) / max(SD(baseline_i), 0.3)   (sample SD; the floor stops "always answers 3" exploding)
    ///   wellness_z = mean(z_i)                                                   (negative = worse than usual)
    /// For a higher-is-worse scale (Hooper) every z is sign-flipped so negative always means worse.
    /// </summary>
    /// <param name="entries">All the athlete's check-ins.</param>
    /// <param name="asOf">Today.</param>
    /// <param name="config">Window, minimum entries and SD floor.</param>
    /// <param name="consented">False when the athlete has not consented to HRV &amp; wellness data.</param>
    /// <param name="direction">Scale direction (default McLean, higher = better).</param>
    public static WellnessResult Compute(
        IEnumerable<WellnessAnswer> entries,
        DateOnly asOf,
        AnalyticsConfig config,
        bool consented = true,
        ScaleDirection direction = ScaleDirection.HigherIsBetter)
    {
        var all = entries.ToList();
        var baseline = all.Where(e => e.Date < asOf && e.Date >= asOf.AddDays(-config.WellnessBaselineDays)).ToList();
        var progress = new HistoryProgress(baseline.Count, config.WellnessMinBaselineEntries, "entries");

        if (!consented)
        {
            return new WellnessResult(MetricAvailability.NotConsented, progress, [], null);
        }
        if (!progress.IsMet)
        {
            return new WellnessResult(MetricAvailability.BuildingBaseline, progress, [], null);
        }
        var today = all.LastOrDefault(e => e.Date == asOf);
        if (today is null)
        {
            return new WellnessResult(MetricAvailability.NoRecentData, progress, [], null);
        }

        var items = new List<WellnessItemScore>();
        foreach (var item in Enum.GetValues<WellnessItem>())
        {
            var values = baseline.Select(e => (double)e.Get(item)).ToList();
            double mean = Stats.Mean(values);
            double sd = Stats.SampleSd(values);
            double sdUsed = Math.Max(sd, config.WellnessSdFloor);
            double z = (today.Get(item) - mean) / sdUsed;
            if (direction == ScaleDirection.HigherIsWorse)
            {
                z = -z;
            }
            items.Add(new WellnessItemScore(item, today.Get(item), mean, sd, sdUsed, z));
        }
        double wellnessZ = Stats.Mean([.. items.Select(i => i.Z)]);
        return new WellnessResult(MetricAvailability.Available, progress, items, wellnessZ);
    }
}
