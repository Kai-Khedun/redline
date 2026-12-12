namespace Redline.Analytics.Load;

/// <summary>
/// Exponentially weighted moving average of daily load (Williams et al. 2017, Br J Sports Med 51:209–210;
/// formula as quoted in Moussa et al. 2019, BMJ Open SEM 5:e000573).
/// </summary>
public static class Ewma
{
    /// <summary>Decay constant λ = 2 / (N + 1). Acute N = 7 → 0.25; chronic N = 28 → 2/29 ≈ 0.0690.</summary>
    /// <param name="windowDays">Window N in days (≥ 1).</param>
    public static double Lambda(int windowDays)
    {
        if (windowDays < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(windowDays), windowDays, "The EWMA window must be at least 1 day.");
        }
        return 2.0 / (windowDays + 1);
    }

    /// <summary>
    /// EWMA_today = load_today × λ + (1 − λ) × EWMA_yesterday.
    /// Seed: on day N − 1 the EWMA is the mean of the first N days (our choice: Williams 2017 does not specify it),
    /// so the result has one value per day and null for the first N − 1 days.
    /// </summary>
    /// <param name="dailyLoads">Daily loads in date order, rest days included as 0.</param>
    /// <param name="windowDays">Window N in days.</param>
    public static IReadOnlyList<double?> Series(IReadOnlyList<double> dailyLoads, int windowDays)
    {
        double lambda = Lambda(windowDays);
        var result = new double?[dailyLoads.Count];
        if (dailyLoads.Count < windowDays)
        {
            return result;
        }

        double ewma = Stats.Mean([.. dailyLoads.Take(windowDays)]);
        result[windowDays - 1] = ewma;
        for (int day = windowDays; day < dailyLoads.Count; day++)
        {
            ewma = dailyLoads[day] * lambda + (1 - lambda) * ewma;
            result[day] = ewma;
        }
        return result;
    }
}
