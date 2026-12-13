using Redline.Analytics.Card;

namespace Redline.Analytics.Tests;

/// <summary>Athlete Card ratings with hand-calculated percentiles.</summary>
public class AthleteCardTests
{
    [Fact]
    public void Normal_cdf_matches_tables()
    {
        Assert.Equal(0.5, AthleteCard.NormalCdf(0), 7);
        Assert.Equal(0.8413447, AthleteCard.NormalCdf(1), 6);   // Φ(1)
        Assert.Equal(0.1586553, AthleteCard.NormalCdf(-1), 6);
        Assert.Equal(0.9772499, AthleteCard.NormalCdf(2), 6);   // Φ(2)
    }

    [Fact]
    public void The_reference_mean_rates_70_and_one_sd_above_rates_90()
    {
        // percentile 0.5 → 40 + 59 × 0.5 = 69.5 → 70 (rounded half away from zero);
        // one SD above → Φ(1) = 0.8413 → 40 + 49.64 = 89.64 → 90.
        Assert.Equal(70, AthleteCard.Rating(0.5));
        Assert.Equal(90, AthleteCard.Rating(AthleteCard.NormalCdf(1)));
        Assert.Equal(40, AthleteCard.Rating(0));
        Assert.Equal(99, AthleteCard.Rating(1));
    }

    [Fact]
    public void Kayden_like_baselines_by_hand()
    {
        // CMJ 41.3 cm: z = (41.3 − 39.4) / 5.2 = 0.3654 → Φ = 0.6426 → 40 + 37.91 = 77.9 → 78.
        // Max speed 8.74 m/s: z = (8.74 − 8.9) / 0.35 = −0.4571 → Φ = 0.3238 → 40 + 19.10 = 59.1 → 59.
        // 10 m 1.69 s (lower is better): z = −(1.69 − 1.70) / 0.08 = +0.125 → Φ = 0.5497 → 40 + 32.43 = 72.4 → 72.
        var card = AthleteCard.Rate(new Dictionary<CardTest, double> { [CardTest.Cmj] = 41.3, [CardTest.MaxSpeed] = 8.74, [CardTest.Sprint10] = 1.69 });

        int? Rating(CardQuality q) => card.Qualities.Single(x => x.Quality == q).Rating;
        Assert.Equal(78, Rating(CardQuality.Power));
        Assert.Equal(59, Rating(CardQuality.Speed));
        Assert.Equal(72, Rating(CardQuality.Acceleration));
        Assert.Equal(3, card.RatedCount);
        Assert.Equal(70, card.Overall);                    // (78 + 59 + 72) / 3 = 69.67 → 70
        Assert.Equal(64.26, card.Qualities.Single(x => x.Quality == CardQuality.Power).Percentile!.Value, 2);
    }

    [Fact]
    public void Unmeasured_qualities_stay_unrated_and_say_what_test_is_needed()
    {
        var card = AthleteCard.Rate(new Dictionary<CardTest, double> { [CardTest.Cmj] = 40, [CardTest.Ift3015] = 20 });

        Assert.Equal(6, card.Qualities.Count);
        var robustness = card.Qualities.Single(q => q.Quality == CardQuality.Robustness);
        Assert.Null(robustness.Rating);
        Assert.Contains("never inferred from injuries", robustness.Missing);
        Assert.Null(card.Qualities.Single(q => q.Quality == CardQuality.RepeatSprint).Rating);   // IFT alone doesn't rate it
        Assert.Equal(70, card.Qualities.Single(q => q.Quality == CardQuality.Aerobic).Rating);    // 20.0 = the reference mean
        Assert.Null(card.Overall);                                                                 // only 2 rated: no overall
    }

    [Fact]
    public void Without_an_ift_the_yo_yo_rates_aerobic_only_so_it_never_counts_twice()
    {
        var card = AthleteCard.Rate(new Dictionary<CardTest, double> { [CardTest.YoYoIr1] = 2800 });
        // z = (2800 − 2500) / 300 = 1 → Φ = 0.8413 → round(40 + 59 × 0.8413) = round(89.64) = 90.
        Assert.Equal(90, card.Qualities.Single(q => q.Quality == CardQuality.Aerobic).Rating);
        var repeat = card.Qualities.Single(q => q.Quality == CardQuality.RepeatSprint);
        Assert.Null(repeat.Rating);
        Assert.Contains("repeated-sprint test", repeat.Missing);
        Assert.Equal(1, card.RatedCount);
    }

    [Fact]
    public void With_an_ift_for_aerobic_the_yo_yo_rates_repeat_sprint()
    {
        var card = AthleteCard.Rate(new Dictionary<CardTest, double> { [CardTest.Ift3015] = 20.0, [CardTest.YoYoIr1] = 2800 });
        Assert.Equal((CardTest?)CardTest.Ift3015, card.Qualities.Single(q => q.Quality == CardQuality.Aerobic).Test);
        Assert.Equal(70, card.Qualities.Single(q => q.Quality == CardQuality.Aerobic).Rating);        // the reference mean
        Assert.Equal(90, card.Qualities.Single(q => q.Quality == CardQuality.RepeatSprint).Rating);   // z = 1, as above
        Assert.Equal([CardQuality.Speed, CardQuality.Acceleration, CardQuality.RepeatSprint, CardQuality.Aerobic, CardQuality.Power, CardQuality.Robustness],
            card.Qualities.Select(q => q.Quality));                                                    // display order kept
    }

    [Fact]
    public void Every_unverified_reference_is_flagged()
    {
        Assert.True(AthleteCard.References.Single(r => r.Test == CardTest.Cmj).Verified);
        Assert.All(AthleteCard.References.Where(r => r.Test != CardTest.Cmj), r => Assert.False(r.Verified));
        Assert.All(AthleteCard.References, r => Assert.True(r.Sd > 0));
    }
}
