namespace Redline.Analytics;

/// <summary>
/// Why a metric is (or is not) shown. Insufficient history is a state, never a zero (brief §14.3), and
/// "not consented" is a different state from "not enough data" (review rule 17).
/// </summary>
public enum MetricAvailability
{
    /// <summary>Enough data: the value can be shown.</summary>
    Available,
    /// <summary>Not enough history yet ("building baseline (n/14)").</summary>
    BuildingBaseline,
    /// <summary>Baseline exists, but there is no reading for today / no recent test.</summary>
    NoRecentData,
    /// <summary>The athlete has not consented to this data category. Show a neutral "not available" to staff.</summary>
    NotConsented,
    /// <summary>Mathematically undefined (e.g. SD = 0 or a zero denominator): show "n/a", never Infinity/NaN.</summary>
    NotApplicable,
}

/// <summary>How much history a metric has against what it needs.</summary>
/// <param name="Have">Days, entries or tests available.</param>
/// <param name="Need">Days, entries or tests required.</param>
/// <param name="Unit">"days", "entries", "values" or "tests".</param>
public sealed record HistoryProgress(int Have, int Need, string Unit)
{
    /// <summary>True when the minimum is met.</summary>
    public bool IsMet => Have >= Need;

    /// <summary>How many more units are needed (0 when met).</summary>
    public int Remaining => Math.Max(0, Need - Have);
}

/// <summary>
/// Descriptive statistics used by every metric. One convention everywhere: the SAMPLE standard deviation (n − 1),
/// as in a spreadsheet's STDEV.S (decided in Phase 2, an open question at review). Never returns NaN or Infinity.
/// </summary>
public static class Stats
{
    /// <summary>Arithmetic mean: Σx / n.</summary>
    /// <param name="values">At least one value.</param>
    public static double Mean(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            throw new ArgumentException("Mean needs at least one value.", nameof(values));
        }
        double sum = 0;
        foreach (double v in values)
        {
            sum += v;
        }
        return sum / values.Count;
    }

    /// <summary>Sample standard deviation: √( Σ(x − mean)² / (n − 1) ).</summary>
    /// <param name="values">At least two values.</param>
    public static double SampleSd(IReadOnlyList<double> values)
    {
        if (values.Count < 2)
        {
            throw new ArgumentException("A sample SD needs at least two values.", nameof(values));
        }
        double mean = Mean(values);
        double sumSquares = 0;
        foreach (double v in values)
        {
            sumSquares += (v - mean) * (v - mean);
        }
        return Math.Sqrt(sumSquares / (values.Count - 1));
    }

    /// <summary>Median (average of the two middle values for an even count).</summary>
    /// <param name="values">At least one value.</param>
    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            throw new ArgumentException("Median needs at least one value.", nameof(values));
        }
        var sorted = values.OrderBy(v => v).ToList();
        int middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }
}
