using System.Text.RegularExpressions;
using Redline.Analytics.Explain;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;

namespace Redline.Analytics.Tests;

/// <summary>The sentences players and coaches read: no jargon, no reasons guessed, no orders.</summary>
public class PlainWordsTests
{
    private static CmjResult Jumped(double pct, bool noise) => new(MetricAvailability.Available, default!, null, 38.9, 40.7, 1, 1, -1.8, pct, -1.7, 1, 0.3, noise, !noise, null, null);

    private static DomainSignal Signal(ReadinessDomain domain, DomainLevel level, MetricAvailability availability = MetricAvailability.Available) =>
        new(domain, availability, level, -1.5, 1.5, "SD", "");

    [Fact]
    public void Every_area_has_a_plain_sentence_and_health_areas_never_carry_a_number()
    {
        var jump = Jumped(-4.5, noise: false);
        Assert.Equal("Morning answers lower than usual", PlainWords.Area(Signal(ReadinessDomain.Wellness, DomainLevel.Amber), jump));
        Assert.Equal("Morning answers as usual or better", PlainWords.Area(Signal(ReadinessDomain.Wellness, DomainLevel.Green), jump)); // green only means "not below"
        Assert.Equal("Heart-rate variability as usual", PlainWords.Area(Signal(ReadinessDomain.Hrv, DomainLevel.Green), jump));
        Assert.Equal("Heart-rate variability well below normal", PlainWords.Area(Signal(ReadinessDomain.Hrv, DomainLevel.Red), jump));
        Assert.Equal("Jumping 4.5% lower than in recent tests", PlainWords.Area(Signal(ReadinessDomain.Cmj, DomainLevel.Amber), jump));
        Assert.Equal("Jumping about the same as in recent tests", PlainWords.Jump(Jumped(-1.1, noise: true)));
        Assert.Equal("Morning answers: still learning what's normal",
            PlainWords.Area(Signal(ReadinessDomain.Wellness, DomainLevel.Unavailable, MetricAvailability.BuildingBaseline), jump));
        // A withheld consent reads like any other missing value.
        Assert.Equal("Heart-rate variability: not available", PlainWords.Area(Signal(ReadinessDomain.Hrv, DomainLevel.Unavailable, MetricAvailability.NotConsented), jump));

        foreach (var domain in new[] { ReadinessDomain.Wellness, ReadinessDomain.Hrv })
        {
            foreach (var level in Enum.GetValues<DomainLevel>())
            {
                string text = PlainWords.Area(Signal(domain, level), jump);
                Assert.DoesNotMatch(new Regex(@"\d"), text);
                Assert.DoesNotMatch(new Regex("HRV|CMJ|EWMA|SWC|z-score|RPE", RegexOptions.IgnoreCase), text);
            }
        }
    }

    [Theory]
    [InlineData(LoadFlagKind.RapidIncrease, 1.59, "Training about 1.6 times the usual amount")]
    [InlineData(LoadFlagKind.WeekChange, 131, "More than double last week's training")]
    [InlineData(LoadFlagKind.WeekChange, 38.4, "Training up 38% on last week")]
    [InlineData(LoadFlagKind.Monotony, 4.2, "Very similar training every day")]
    public void Load_flags_read_as_training(LoadFlagKind kind, double value, string expected) =>
        Assert.Equal(expected, PlainWords.Training(new LoadFlag(kind, value, 0)));

    [Fact]
    public void Training_now_reads_as_more_or_less_than_usual_and_never_guesses()
    {
        static string Now(params int[] loads) => PlainWords.TrainingNow(LoadAnalysis.Analyse(TestData.Series(loads), AnalyticsConfig.Default));
        int[] month = [.. Enumerable.Repeat(100, 28)];

        Assert.Equal("Training: still learning what's normal", Now(100, 100, 100));
        Assert.Equal("Training about as much as usual", Now(month));
        // EWMA after 100s: two days of 300 → acute 187.5, chronic 126.6 → 1.48 (above 1.3, not above 1.5).
        Assert.Equal("Training more than usual", Now([.. month, 300, 300]));
        // One day of 500 → 200 / 127.6 = 1.57 (above 1.5).
        Assert.Equal("Training about 1.6 times the usual amount", Now([.. month, 500]));
        // Two rest days → 56.25 / 86.7 = 0.65 (under 0.8).
        Assert.Equal("Training less than usual", Now([.. month, 0, 0]));
    }

    [Fact]
    public void Verdicts_start_a_conversation_and_efforts_follow_the_published_scale()
    {
        Assert.Equal("Talk to Sipho today", PlainWords.Verdict(ReadinessStatus.Flag, "Sipho"));
        Assert.All(Enum.GetValues<ReadinessStatus>(), s => Assert.DoesNotMatch(new Regex("rest|injur|risk|don't|do not", RegexOptions.IgnoreCase), PlainWords.Verdict(s, "Sipho") + PlainWords.VerdictForPlayer(s)));
        Assert.Equal("Worth a chat with the staff today", PlainWords.VerdictForPlayer(ReadinessStatus.Flag));
        // Foster et al. 2001: 1 very, very easy, 2 easy, 3 moderate, 4 somewhat hard, 5 hard, 7 very hard.
        Assert.Equal(["rest", "very, very easy", "easy", "moderate", "somewhat hard", "hard", "very hard"], new[] { 0, 1, 2, 3, 4, 5, 7 }.Select(PlainWords.Effort));
        Assert.Equal(["Not enough history yet", "Less than usual", "About normal", "More than usual"],
            new double?[] { null, 0.7, 0.96, 1.4 }.Select(r => PlainWords.SquadTraining(r, AnalyticsConfig.Default)));
    }
}
