using Redline.Analytics.Hrv;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Wellness;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

public class WellnessScoresTests
{
    /// <summary>
    /// 14 baseline days (days 1–14) then today (day 15).
    /// Sleep alternates 4, 3 → mean 3.5, sample SD = √(14 × 0.25 / 13) = 0.5189 → today 2: z = (2 − 3.5) / 0.5189 = −2.8909.
    /// Stress is always 3 → SD 0 → floor 0.3 → today 2: z = (2 − 3) / 0.3 = −3.3333.
    /// Fatigue, soreness and mood are always 4 → SD 0 → floor 0.3 → today 4: z = 0.
    /// wellness_z = (0 − 2.8909 + 0 − 3.3333 + 0) / 5 = −1.2448.
    /// </summary>
    private static List<WellnessAnswer> Fixture(bool includeToday = true)
    {
        var entries = Enumerable.Range(1, 14)
            .Select(d => new WellnessAnswer(Day(d), Fatigue: 4, Sleep: d % 2 == 1 ? 4 : 3, Soreness: 4, Stress: 3, Mood: 4))
            .ToList();
        if (includeToday)
        {
            entries.Add(new WellnessAnswer(Day(15), 4, 2, 4, 2, 4));
        }
        return entries;
    }

    [Fact]
    public void Item_z_scores_and_wellness_z_match_the_hand_calculation()
    {
        var result = WellnessScores.Compute(Fixture(), Day(15), Config, consented: true);

        Assert.Equal(MetricAvailability.Available, result.Availability);
        var sleep = result.Items.Single(i => i.Item == WellnessItem.Sleep);
        Assert.Equal(2, sleep.Raw);
        Assert.Equal(3.5, sleep.BaselineMean, 9);
        Assert.Equal(0.5189, sleep.BaselineSd, 4);
        Assert.Equal(-2.8909, sleep.Z, 4);

        var stress = result.Items.Single(i => i.Item == WellnessItem.Stress);
        Assert.Equal(0, stress.BaselineSd);
        Assert.Equal(0.3, stress.SdUsed); // SD floor
        Assert.Equal(-3.3333, stress.Z, 4);

        Assert.Equal(-1.2448, result.WellnessZ!.Value, 4);
    }

    [Fact]
    public void Higher_is_worse_scales_are_sign_flipped()
    {
        var result = WellnessScores.Compute(Fixture(), Day(15), Config, consented: true, direction: ScaleDirection.HigherIsWorse);
        Assert.Equal(2.8909, result.Items.Single(i => i.Item == WellnessItem.Sleep).Z, 4);
    }

    [Fact]
    public void Needs_14_baseline_entries_excluding_today_and_older_than_28_days()
    {
        // Only 13 baseline days → building baseline (13/14).
        var thirteen = Fixture().Where(e => e.Date != Day(1)).ToList();
        var building = WellnessScores.Compute(thirteen, Day(15), Config, consented: true);
        Assert.Equal(MetricAvailability.BuildingBaseline, building.Availability);
        Assert.Equal(13, building.Baseline.Have);
        Assert.Equal(14, building.Baseline.Need);
        Assert.Null(building.WellnessZ);

        // On day 44 every entry (days 1–15) is more than 28 days old: none count.
        var stale = WellnessScores.Compute(Fixture(), Day(44), Config, consented: true);
        Assert.Equal(0, stale.Baseline.Have);
    }

    [Fact]
    public void No_check_in_today_and_no_consent_are_separate_states()
    {
        Assert.Equal(MetricAvailability.NoRecentData, WellnessScores.Compute(Fixture(includeToday: false), Day(15), Config, consented: true).Availability);
        Assert.Equal(MetricAvailability.NotConsented, WellnessScores.Compute(Fixture(), Day(15), Config, consented: false).Availability);
    }

    [Fact]
    public void Answer_lookup_returns_each_item()
    {
        var answer = new WellnessAnswer(Day(1), 1, 2, 3, 4, 5);
        Assert.Equal([1, 2, 3, 4, 5], Enum.GetValues<WellnessItem>().Select(answer.Get));
    }
}

public class HrvTrendTests
{
    /// <summary>
    /// 28 daily readings: days 1–21 alternate 4.2, 4.0 (11 × 4.2, 10 × 4.0), days 22–28 are 3.8.
    ///   base60 = 112.8 / 28 = 4.0286; sample SD60 = 0.16069; CV60 = 3.9887%; SWC% = 0.5 × CV60 = 1.9943%
    ///   band = 4.0286 × (1 ± 0.019943) = [3.9482, 4.1089]; roll7 = 3.8 → below the band
    ///   deviation = (3.8 − 4.0286) / (4.0286 × 0.019943) = −2.8449 SWC
    /// </summary>
    private static List<HrvReadingInput> Fixture() =>
        [.. Enumerable.Range(1, 28).Select(d => new HrvReadingInput(Day(d), d <= 21 ? (d % 2 == 1 ? 4.2 : 4.0) : 3.8, d <= 21 ? 50 : 56))];

    [Fact]
    public void Band_and_trend_match_the_hand_calculation()
    {
        var result = HrvTrend.Compute(Fixture(), Day(28), Day(1), Config, consented: true);

        Assert.Equal(MetricAvailability.Available, result.Availability);
        Assert.Equal(4.0286, result.Baseline60!.Value, 4);
        Assert.Equal(3.9887, result.Cv60Pct!.Value, 4);
        Assert.Equal(1.9943, result.SwcPct!.Value, 4);
        Assert.Equal(3.9482, result.BandLower!.Value, 4);
        Assert.Equal(4.1089, result.BandUpper!.Value, 4);
        Assert.Equal(3.8, result.Rolling7!.Value, 9);
        Assert.Equal(HrvBandPosition.Below, result.Position);
        Assert.Equal(-2.8449, result.DeviationSwc!.Value, 4);
        Assert.True(result.IsProvisional); // 28 days of history < 60
        Assert.Equal(56, result.RestingHr7);   // ↓HRV with ↑resting HR: show both
        Assert.Equal(51.5, result.RestingHr60!.Value, 9); // (21 × 50 + 7 × 56) / 28 = 1,442 / 28
    }

    [Fact]
    public void Within_and_above_the_band()
    {
        var steady = Enumerable.Range(1, 28).Select(d => new HrvReadingInput(Day(d), d % 2 == 1 ? 4.2 : 4.0, null)).ToList();
        var within = HrvTrend.Compute(steady, Day(28), Day(1), Config, consented: true);
        Assert.Equal(HrvBandPosition.Within, within.Position);
        Assert.Null(within.RestingHr7);

        var high = Enumerable.Range(1, 28).Select(d => new HrvReadingInput(Day(d), d <= 21 ? (d % 2 == 1 ? 4.2 : 4.0) : 4.6, null)).ToList();
        Assert.Equal(HrvBandPosition.Above, HrvTrend.Compute(high, Day(28), Day(1), Config, consented: true).Position);
    }

    [Fact]
    public void Never_flags_on_one_day_needs_3_values_in_7_days_and_28_toward_the_baseline()
    {
        // 28 baseline values but only 2 in the last 7 days → no trend today.
        var sparse = Fixture().Where(r => r.Date <= Day(21) || r.Date == Day(27) || r.Date == Day(28)).ToList();
        sparse.AddRange(Enumerable.Range(1, 5).Select(i => new HrvReadingInput(Day(1).AddDays(-i), 4.1, null)));
        Assert.Equal(MetricAvailability.NoRecentData, HrvTrend.Compute(sparse, Day(28), Day(1).AddDays(-5), Config, consented: true).Availability);

        var building = HrvTrend.Compute(Fixture().Take(27), Day(27), Day(1), Config, consented: true);
        Assert.Equal(MetricAvailability.BuildingBaseline, building.Availability);
        Assert.Equal(27, building.BaselineValues.Have);
    }

    [Fact]
    public void Identical_values_have_no_band_and_consent_is_respected()
    {
        var flat = Enumerable.Range(1, 28).Select(d => new HrvReadingInput(Day(d), 4.0, null)).ToList();
        var result = HrvTrend.Compute(flat, Day(28), Day(1), Config, consented: true);
        Assert.Equal(MetricAvailability.NotApplicable, result.Availability);
        Assert.Null(result.DeviationSwc);

        Assert.Equal(MetricAvailability.NotConsented, HrvTrend.Compute(Fixture(), Day(28), Day(1), Config, consented: false).Availability);
    }

    [Fact]
    public void Baseline_is_no_longer_provisional_after_60_days()
    {
        var long70 = Enumerable.Range(1, 70).Select(d => new HrvReadingInput(Day(d), d % 2 == 1 ? 4.2 : 4.0, null)).ToList();
        Assert.False(HrvTrend.Compute(long70, Day(70), Day(1), Config, consented: true).IsProvisional);
    }
}

public class CmjChangeTests
{
    /// <summary>
    /// Previous six tests 40, 41, 39, 40, 42, 38 cm → baseline 40.0, sample SD √(10/5) = 1.4142 (floor 2.5% × 40 = 1.0).
    /// Latest 37 cm → Δ −3.0 cm (−7.5%), deviation −3 / 1.4142 = −2.1213 SD.
    /// Consecutive differences 1, −2, 1, 2, −4 → SD 2.5100 → TE = 2.5100 / √2 = 1.7748 cm. SWC = 0.3 × 1.4142 = 0.4243 cm.
    /// |Δ| = 3 &gt; TE and &gt; SWC → a real change ("clear decrease", beyond 2 SD).
    /// </summary>
    private static List<CmjTestInput> Fixture(double latestCm, int latestDay = 43)
    {
        double[] previous = [40, 41, 39, 40, 42, 38];
        var tests = previous.Select((h, i) => new CmjTestInput(Day(1 + 7 * i), h, 0.45)).ToList();
        tests.Add(new CmjTestInput(Day(latestDay), latestCm, 0.40));
        return tests;
    }

    [Fact]
    public void Change_deviation_te_and_swc_match_the_hand_calculation()
    {
        var result = CmjChange.Compute(Fixture(37), Day(43), Config, consented: true);

        Assert.Equal(MetricAvailability.Available, result.Availability);
        Assert.Equal(40.0, result.BaselineCm!.Value, 9);
        Assert.Equal(1.4142, result.WithinSdCm!.Value, 4);
        Assert.Equal(1.4142, result.SdUsedCm!.Value, 4);
        Assert.Equal(-3.0, result.ChangeCm!.Value, 9);
        Assert.Equal(-7.5, result.ChangePct!.Value, 9);
        Assert.Equal(-2.1213, result.DeviationSd!.Value, 4);
        Assert.Equal(1.7748, result.TypicalErrorCm!.Value, 4);
        Assert.Equal(0.4243, result.SwcCm!.Value, 4);
        Assert.False(result.IsWithinNoise);
        Assert.True(result.IsRealChange);
        Assert.Equal(0.40, result.LatestRsiMod);
        Assert.Equal(0.45, result.BaselineRsiMod!.Value, 9);
    }

    [Fact]
    public void Small_change_is_within_noise()
    {
        // Δ = −0.5 cm, smaller than TE 1.77 cm → faded "within noise".
        var result = CmjChange.Compute(Fixture(39.5), Day(43), Config, consented: true);
        Assert.True(result.IsWithinNoise);
        Assert.False(result.IsRealChange);
    }

    [Fact]
    public void Baseline_uses_only_the_previous_six_tests_never_the_season_best()
    {
        // Eight tests: the oldest two (50 cm!) are outside the 6-test window and must not lift the baseline.
        var tests = new List<CmjTestInput> { new(Day(1), 50, null), new(Day(2), 50, null) };
        tests.AddRange(Fixture(37).Select(t => t with { Date = t.Date.AddDays(10) }));
        Assert.Equal(40.0, CmjChange.Compute(tests, Day(53), Config, consented: true).BaselineCm!.Value, 9);
    }

    [Fact]
    public void Needs_two_previous_tests_and_a_test_in_the_last_7_days()
    {
        var one = new[] { new CmjTestInput(Day(1), 40, null), new CmjTestInput(Day(8), 39, null) };
        var building = CmjChange.Compute(one, Day(8), Config, consented: true);
        Assert.Equal(MetricAvailability.BuildingBaseline, building.Availability);
        Assert.Equal(1, building.Baseline.Have);
        Assert.Equal(39, building.LatestCm);

        Assert.Equal(MetricAvailability.BuildingBaseline, CmjChange.Compute([], Day(8), Config, consented: true).Availability);

        // Latest test 8 days ago → still computed, but not counted for today.
        Assert.Equal(MetricAvailability.NoRecentData, CmjChange.Compute(Fixture(37, latestDay: 43), Day(50), Config, consented: true).Availability);
    }

    [Fact]
    public void Two_test_baseline_uses_the_sd_floor_and_falls_back_for_te()
    {
        // Baseline 40.0 and 40.1 → SD 0.0707 &lt; floor 2.5% × 40.05 = 1.00125 → the floor is used; with one difference TE = SD used.
        var tests = new[] { new CmjTestInput(Day(1), 40.0, null), new CmjTestInput(Day(8), 40.1, null), new CmjTestInput(Day(15), 39.0, null) };
        var result = CmjChange.Compute(tests, Day(15), Config, consented: true);
        Assert.Equal(1.00125, result.SdUsedCm!.Value, 1e-9);
        Assert.Equal(result.SdUsedCm, result.TypicalErrorCm);
        Assert.Null(result.BaselineRsiMod);
    }

    [Fact]
    public void Without_performance_consent_jump_tests_are_not_consented()
    {
        var result = CmjChange.Compute(Fixture(37), Day(43), Config, consented: false);
        Assert.Equal(MetricAvailability.NotConsented, result.Availability);
        Assert.Null(result.LatestCm);
    }

    [Fact]
    public void Rtp_reference_is_the_mean_of_the_last_four_pre_injury_tests()
    {
        // Pre-injury tests …, 39, 40, 42, 38 → reference 39.75 cm. Latest test after the injury 36 cm → 90.57%.
        var tests = Fixture(36, latestDay: 60);
        Assert.Equal(90.5660, CmjChange.PercentOfPreInjury(tests, Day(50), Day(60), Config)!.Value, 4);

        Assert.Null(CmjChange.PercentOfPreInjury(tests, Day(1), Day(60), Config));  // no pre-injury test
        Assert.Null(CmjChange.PercentOfPreInjury(tests, Day(61), Day(60), Config)); // no test since the injury
    }
}
