using Redline.Analytics.Hrv;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;
using Redline.Analytics.Wellness;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

/// <summary>"Your line" draws the same ranges the readiness status uses.</summary>
public class UsualLineTests
{
    [Fact]
    public void Training_lies_over_0_8_to_1_3_times_what_the_player_is_used_to()
    {
        // 28 days of 100 AU: acute = chronic = 100 → range 80–130, inside.
        // Day 29 with 500 AU: acute = 0.75 × 100 + 0.25 × 500 = 200; chronic = 100 + (2/29) × 400 = 127.586
        // → range 102.069–165.862, and 200 is above it.
        var line = UsualLine.Training(Series([.. Repeat([100], 28), 500]), days: 3, Config);

        Assert.Equal([Day(27), Day(28), Day(29)], line.Select(p => p.Date));
        Assert.Null(line[0].Value); // 27 days of history: still building
        Assert.Null(line[0].Side);
        Assert.Equal((100, 80, 130), (Math.Round(line[1].Value!.Value, 9), Math.Round(line[1].Low!.Value, 9), Math.Round(line[1].High!.Value, 9)));
        Assert.Equal(UsualSide.Inside, line[1].Side);
        Assert.Equal(200, line[2].Value!.Value, 9);
        Assert.Equal(102.069, line[2].Low!.Value, 3);
        Assert.Equal(165.862, line[2].High!.Value, 3);
        Assert.Equal(UsualSide.Above, line[2].Side);
    }

    [Fact]
    public void Mornings_are_measured_in_the_players_own_usual_variation_and_a_missed_day_stays_empty()
    {
        // Always 3 for 14 days → SD 0 → floor 0.3. Day 15: no check-in. Day 16: all 2 → z = (2 − 3) / 0.3 = −3.333.
        List<WellnessAnswer> answers = [.. Enumerable.Range(1, 14).Select(d => new WellnessAnswer(Day(d), 3, 3, 3, 3, 3)), new(Day(16), 2, 2, 2, 2, 2)];
        var line = UsualLine.Mornings(answers, Day(14), Day(16), Config);

        Assert.Equal(new UsualPoint(Day(14), null, null, null), line[0]); // 13 earlier answers: still building
        Assert.Equal(new UsualPoint(Day(15), null, -1, 1), line[1]);
        Assert.Null(line[1].Side);
        Assert.Equal(-3.333, line[2].Value!.Value, 3);
        Assert.Equal(UsualSide.Below, line[2].Side);
    }

    [Fact]
    public void Heart_rate_variability_lies_over_the_60_day_band()
    {
        // 28 readings alternating 4.0 and 4.2: mean 4.1, sample SD = √(28 × 0.01 / 27) = 0.101835 → half of it = 0.050918.
        // The last 7 (4.2, 4.0, … ending on day 28 = 4.2): four 4.2 and three 4.0 → 4.1143, inside 4.0491–4.1509.
        List<HrvReadingInput> readings = [.. Enumerable.Range(1, 28).Select(d => new HrvReadingInput(Day(d), d % 2 == 0 ? 4.2 : 4.0, null))];
        var line = UsualLine.HeartRateVariability(readings, Day1, Day(27), Day(28), Config);

        Assert.Null(line[0].Low); // 27 readings: still building
        Assert.Equal(4.1143, line[1].Value!.Value, 4);
        Assert.Equal(4.0491, line[1].Low!.Value, 4);
        Assert.Equal(4.1509, line[1].High!.Value, 4);
        Assert.Equal(UsualSide.Inside, line[1].Side);
    }

    [Fact]
    public void A_jump_counts_only_when_it_is_beyond_the_tests_own_noise()
    {
        // Three tests of 40 cm: SD 0 → floor 2.5% = 1 cm, and the typical error has the same floor → range 39–41.
        List<CmjTestInput> tests = [new(Day(1), 40, null), new(Day(8), 40, null), new(Day(15), 40, null), new(Day(22), 38.5, null)];
        var line = UsualLine.Jumps(tests, Day(22), count: 10, Config);

        Assert.Equal(4, line.Count);
        Assert.Equal(new UsualPoint(Day(1), 40, null, null), line[0]); // needs 2 earlier tests
        Assert.Null(line[1].Low);
        Assert.Equal(new UsualPoint(Day(22), 38.5, 39, 41), line[3]);
        Assert.Equal(UsualSide.Below, line[3].Side);
    }

    [Fact]
    public void Below_the_line_and_an_amber_or_red_status_are_always_the_same_thing()
    {
        var random = new Random(11);
        for (int player = 0; player < 60; player++)
        {
            double jump = 34 + random.NextDouble() * 12;
            List<CmjTestInput> tests = [.. Enumerable.Range(0, 9).Select(w => new CmjTestInput(Day(1 + 7 * w), jump + 5 * (random.NextDouble() - 0.5), null))];
            List<HrvReadingInput> readings = [.. Enumerable.Range(1, 57).Select(d => new HrvReadingInput(Day(d), 4 + 0.4 * (random.NextDouble() - 0.5) - (d > 50 ? 0.1 * random.NextDouble() : 0), null))];
            List<WellnessAnswer> answers = [.. Enumerable.Range(1, 57).Select(d => new WellnessAnswer(Day(d), random.Next(2, 6), random.Next(2, 5), random.Next(1, 6), random.Next(3, 5), random.Next(1, 5)))];
            var today = Day(57);

            Same(UsualLine.Jumps(tests, today, 1, Config)[^1], ReadinessEngine.FromCmj(CmjChange.Compute(tests, today, Config, consented: true), Config));
            Same(UsualLine.HeartRateVariability(readings, Day1, today, today, Config)[^1], ReadinessEngine.FromHrv(HrvTrend.Compute(readings, today, Day1, Config, consented: true), Config));
            Same(UsualLine.Mornings(answers, today, today, Config)[^1], ReadinessEngine.FromWellness(WellnessScores.Compute(answers, today, Config, consented: true), Config));
        }

        static void Same(UsualPoint point, DomainSignal signal)
        {
            Assert.NotEqual(DomainLevel.Unavailable, signal.Level);
            Assert.Equal(signal.Level is DomainLevel.Amber or DomainLevel.Red, point.Side == UsualSide.Below);
        }
    }
}
