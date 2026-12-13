namespace Redline.Analytics.Card;

/// <summary>The six qualities on the Athlete Card (brief §4.5 step 8).</summary>
public enum CardQuality
{
    /// <summary>Top speed (maximal sprint speed).</summary>
    Speed,
    /// <summary>Getting up to speed (10 m sprint).</summary>
    Acceleration,
    /// <summary>Repeating high-intensity efforts (Yo-Yo IR1, when a 30-15 IFT rates aerobic).</summary>
    RepeatSprint,
    /// <summary>Intermittent aerobic fitness (30-15 IFT, else Yo-Yo IR1).</summary>
    Aerobic,
    /// <summary>Lower-body power (countermovement jump).</summary>
    Power,
    /// <summary>Strength qualities (e.g. eccentric hamstring strength): not rated from the onboarding tests.</summary>
    Robustness,
}

/// <summary>A baseline test the card can read.</summary>
public enum CardTest
{
    /// <summary>Maximal sprint speed (m/s).</summary>
    MaxSpeed,
    /// <summary>10 m sprint time (s), standing start.</summary>
    Sprint10,
    /// <summary>Countermovement jump height (cm).</summary>
    Cmj,
    /// <summary>30-15 Intermittent Fitness Test, V_IFT (km/h).</summary>
    Ift3015,
    /// <summary>Yo-Yo Intermittent Recovery level 1 distance (m).</summary>
    YoYoIr1,
}

/// <summary>
/// How a test maps to a rating: a reference distribution for senior professional male footballers.
/// </summary>
/// <param name="Test">The test.</param>
/// <param name="Mean">Reference mean.</param>
/// <param name="Sd">Reference SD.</param>
/// <param name="Unit">Unit of the test value.</param>
/// <param name="HigherIsBetter">False for times.</param>
/// <param name="Source">Where the reference comes from.</param>
/// <param name="Verified">False when the mean or SD is our assumption, not checked in a source we read.</param>
public sealed record CardReference(CardTest Test, double Mean, double Sd, string Unit, bool HigherIsBetter, string Source, bool Verified);

/// <summary>One quality on the card.</summary>
/// <param name="Quality">Which quality.</param>
/// <param name="Rating">40–99, or null when no test measures it yet.</param>
/// <param name="Test">The test it was rated from, or null.</param>
/// <param name="Value">The athlete's test value, or null.</param>
/// <param name="Percentile">Where the value sits in the reference distribution (0–100), or null.</param>
/// <param name="Reference">The reference used, or null.</param>
/// <param name="Missing">What test would rate it, when not rated.</param>
public sealed record QualityRating(CardQuality Quality, int? Rating, CardTest? Test, double? Value, double? Percentile, CardReference? Reference, string? Missing);

/// <summary>The card.</summary>
/// <param name="Overall">Mean of the rated qualities (rounded), or null with fewer than the minimum rated.</param>
/// <param name="Qualities">All six qualities, rated or not.</param>
/// <param name="RatedCount">How many qualities have a rating.</param>
public sealed record AthleteCardResult(int? Overall, IReadOnlyList<QualityRating> Qualities, int RatedCount);

/// <summary>
/// Athlete Card ratings from baseline tests via documented percentile mappings (brief §4.5).
///   z = (value − reference mean) / reference SD, with the sign flipped for times (lower is better);
///   percentile = Φ(z) (standard normal CDF); rating = round(40 + 59 × percentile), so the reference mean is 70 and
///   the scale runs 40–99. Overall = round(mean of the rated qualities), shown only with at least 3 rated.
/// Each test result rates one quality at most, so no result counts twice in the overall. A quality no test measures
/// stays unrated ("needs a … test"): Redline never invents one, and never infers robustness from injury history.
/// </summary>
public static class AthleteCard
{
    /// <summary>Lowest rating (a value far below the reference).</summary>
    public const int MinRating = 40;

    /// <summary>Highest rating.</summary>
    public const int MaxRating = 99;

    /// <summary>The overall needs at least this many rated qualities.</summary>
    public const int MinRatedForOverall = 3;

    /// <summary>
    /// Reference distributions. CMJ: Haugen et al. 2013 (IJSPP 8:148–156), national-team players 39.4 ± 5.2 cm.
    /// Max sprint speed: Haugen 2013 reports peak velocity 8.8–9.0 m/s; we use 8.9 with an assumed SD of 0.35.
    /// 10 m: Haugen's 1.51 s used a foot-release start, which is ~0.15–0.2 s faster than Redline's standing start;
    /// 1.70 ± 0.08 s is our assumption for a standing start. 30-15 IFT and Yo-Yo IR1: commonly quoted elite values
    /// (notes §6, unverified). Every assumption is flagged (<see cref="CardReference.Verified"/> = false) and shown.
    /// </summary>
    public static IReadOnlyList<CardReference> References { get; } =
    [
        new(CardTest.Cmj, 39.4, 5.2, "cm", true, "Haugen et al. 2013, IJSPP 8:148–156 (national team)", true),
        new(CardTest.MaxSpeed, 8.9, 0.35, "m/s", true, "Haugen et al. 2013 (peak velocity 8.8–9.0 m/s); SD assumed", false),
        new(CardTest.Sprint10, 1.70, 0.08, "s", false, "Standing-start value, our assumption (Haugen 2013's 1.51 s used a faster foot-release start)", false),
        new(CardTest.Ift3015, 20.0, 1.0, "km/h", true, "Commonly quoted elite value (notes §6), unverified", false),
        new(CardTest.YoYoIr1, 2500, 300, "m", true, "Commonly quoted elite range 2,200–2,800 m (notes §6), unverified", false),
    ];

    /// <summary>Which test rates each quality, in order of preference, and what to say when none was done.</summary>
    private static readonly (CardQuality Quality, CardTest[] Tests, string Missing)[] Map =
    [
        (CardQuality.Speed, [CardTest.MaxSpeed], "needs a maximal sprint speed test"),
        (CardQuality.Acceleration, [CardTest.Sprint10], "needs a 10 m sprint"),
        (CardQuality.RepeatSprint, [CardTest.YoYoIr1], "needs a repeated-sprint test (e.g. 6 × 40 m), or a Yo-Yo IR1 alongside a 30-15 IFT"),
        (CardQuality.Aerobic, [CardTest.Ift3015, CardTest.YoYoIr1], "needs a 30-15 IFT or Yo-Yo IR1"),
        (CardQuality.Power, [CardTest.Cmj], "needs a countermovement jump"),
        (CardQuality.Robustness, [], "needs a strength screen (e.g. Nordic hamstring); never inferred from injuries"),
    ];

    /// <summary>Rates the card from the athlete's latest completed baseline values.</summary>
    /// <param name="tests">Latest value per test (missing tests are simply absent).</param>
    public static AthleteCardResult Rate(IReadOnlyDictionary<CardTest, double> tests)
    {
        var references = References.ToDictionary(r => r.Test);
        // Aerobic picks its test before repeat-sprint does: with a 30-15 IFT the Yo-Yo is free to rate repeat-sprint;
        // without one, the Yo-Yo rates aerobic and repeat-sprint stays unrated (one result never counts twice).
        var used = new HashSet<CardTest>();
        var byQuality = new Dictionary<CardQuality, QualityRating>();
        foreach (var (quality, candidates, missing) in Map.OrderBy(m => m.Quality == CardQuality.RepeatSprint ? 1 : 0))
        {
            var test = candidates.Cast<CardTest?>().FirstOrDefault(t => tests.ContainsKey(t!.Value) && !used.Contains(t.Value));
            if (test is not { } found)
            {
                byQuality[quality] = new QualityRating(quality, null, null, null, null, null, missing);
                continue;
            }
            used.Add(found);
            var reference = references[found];
            double value = tests[found];
            double percentile = Percentile(value, reference);
            byQuality[quality] = new QualityRating(quality, Rating(percentile), found, value, percentile * 100, reference, null);
        }
        var qualities = Map.Select(m => byQuality[m.Quality]).ToList();
        var rated = qualities.Where(q => q.Rating is not null).ToList();
        int? overall = rated.Count >= MinRatedForOverall ? (int)Math.Round(rated.Average(q => q.Rating!.Value), MidpointRounding.AwayFromZero) : null;
        return new AthleteCardResult(overall, qualities, rated.Count);
    }

    /// <summary>Φ(z) of the value against the reference, with times reversed (a faster time is a higher percentile).</summary>
    public static double Percentile(double value, CardReference reference)
    {
        double z = (value - reference.Mean) / reference.Sd;
        return NormalCdf(reference.HigherIsBetter ? z : -z);
    }

    /// <summary>rating = round(40 + 59 × percentile), percentile 0–1.</summary>
    public static int Rating(double percentile) =>
        Math.Clamp((int)Math.Round(MinRating + (MaxRating - MinRating) * percentile, MidpointRounding.AwayFromZero), MinRating, MaxRating);

    /// <summary>
    /// Standard normal CDF via the error function: Φ(z) = ½ (1 + erf(z / √2)), with erf from Abramowitz &amp; Stegun 7.1.26
    /// (absolute error &lt; 1.5 × 10⁻⁷).
    /// </summary>
    public static double NormalCdf(double z)
    {
        double x = Math.Abs(z) / Math.Sqrt(2);
        double t = 1 / (1 + 0.3275911 * x);
        double erf = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return z >= 0 ? 0.5 * (1 + erf) : 0.5 * (1 - erf);
    }
}
