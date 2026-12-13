using Redline.Analytics.Explain;
using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;
using Redline.Analytics.Wellness;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

/// <summary>Readiness rule and waterfall, with domain results built directly so every branch is explicit.</summary>
public class ReadinessTests
{
    private static readonly HistoryProgress Met = new(20, 14, "entries");

    private static WellnessResult Wellness(double? z) => z is double value
        ? new WellnessResult(MetricAvailability.Available, Met, [], value)
        : new WellnessResult(MetricAvailability.BuildingBaseline, new HistoryProgress(10, 14, "entries"), [], null);

    private static HrvResult Hrv(double? deviationSwc, HrvBandPosition position = HrvBandPosition.Within) => deviationSwc is double d
        ? new HrvResult(MetricAvailability.Available, new(5, 3, "values"), new(40, 28, "values"), 3.9, 4.0, 4, 2, 3.92, 4.08, position, d, false, null, null)
        : new HrvResult(MetricAvailability.NotConsented, new(0, 3, "values"), new(0, 28, "values"), null, null, null, null, null, null, null, null, false, null, null);

    private static CmjResult Cmj(double? deviationSd, bool withinNoise = false) => deviationSd is double d
        ? new CmjResult(MetricAvailability.Available, new(6, 2, "tests"), Day(10), 38, 40, 1, 1, d, d * 2.5, d, 1, 0.3, withinNoise, !withinNoise, null, null)
        : new CmjResult(MetricAvailability.NoRecentData, new(6, 2, "tests"), Day(1), 40, 40, 1, 1, 0, 0, 0, 1, 0.3, true, false, null, null);

    private static LoadSummary Load(params LoadFlagKind[] flags)
    {
        var empty = DailyLoadSeries.Build([], Day(1), Day(1), Config);
        var acwr = AcuteChronic.EwmaRatio(empty, Config);
        return new LoadSummary(empty, acwr, acwr, WeeklyLoad.WeekChange(empty), WeeklyLoad.MonotonyAndStrain(empty), 100, false,
            [.. flags.Select(k => new LoadFlag(k, k == LoadFlagKind.RapidIncrease ? 1.62 : k == LoadFlagKind.WeekChange ? 38 : 2.4,
                k == LoadFlagKind.RapidIncrease ? 1.5 : k == LoadFlagKind.WeekChange ? 15 : 2.0))]);
    }

    [Fact]
    public void All_domains_within_one_sd_is_ready_but_small_dips_still_show_in_the_index()
    {
        // Status uses the ±1 SD rule; the index is 100 − Σ weight × bad-direction deviation (brief §5.8):
        // 100 − 10 × 0.4 (wellness) − 0 (HRV above mean) − 8 × 0.8 (CMJ) = 100 − 4.0 − 6.4 = 89.6.
        var result = ReadinessEngine.Assess(Wellness(-0.4), Hrv(0.3), Cmj(-0.8), Load(), Config);
        Assert.Equal(ReadinessStatus.Ready, result.Status);
        Assert.Equal(89.6m, result.Index!.Index);
        Assert.Empty(result.Reasons);
    }

    [Fact]
    public void One_domain_beyond_one_sd_is_caution()
    {
        var result = ReadinessEngine.Assess(Wellness(-1.22), Hrv(0.2), Cmj(0.5), Load(), Config);
        Assert.Equal(ReadinessStatus.Caution, result.Status);
        Assert.Equal(DomainLevel.Amber, result.Domains.Single(d => d.Domain == ReadinessDomain.Wellness).Level);
        Assert.Contains("wellness z -1.22 (below usual)", result.Reasons);
    }

    [Fact]
    public void Two_amber_domains_or_one_beyond_two_sd_is_flag()
    {
        Assert.Equal(ReadinessStatus.Flag, ReadinessEngine.Assess(Wellness(-1.7), Hrv(-1.8, HrvBandPosition.Below), Cmj(0), Load(), Config).Status);
        var red = ReadinessEngine.Assess(Wellness(-2.3), Hrv(0), Cmj(0), Load(), Config);
        Assert.Equal(ReadinessStatus.Flag, red.Status);
        Assert.Equal(DomainLevel.Red, red.Domains[0].Level);
        Assert.Equal("wellness z -2.30 (well below usual)", red.Reasons[0]);
    }

    [Fact]
    public void Load_flags_add_a_badge_but_never_change_the_status()
    {
        var result = ReadinessEngine.Assess(Wellness(0), Hrv(0), Cmj(0), Load(LoadFlagKind.RapidIncrease, LoadFlagKind.WeekChange), Config);
        Assert.Equal(ReadinessStatus.Ready, result.Status);
        Assert.Equal(2, result.LoadFlags.Count);
        Assert.Contains("acute load is 1.6× chronic (EWMA)", result.Reasons);
        Assert.Contains("load rose 38% week-on-week", result.Reasons);
        Assert.Equal(88m, result.Index!.Index); // 100 − 6 × 2 flags
    }

    [Fact]
    public void Two_unavailable_domains_is_insufficient_data_with_no_index()
    {
        var result = ReadinessEngine.Assess(Wellness(null), Hrv(null), Cmj(-1.5), Load(), Config);
        Assert.Equal(ReadinessStatus.InsufficientData, result.Status);
        Assert.Null(result.Index);
        // HRV is missing because of consent: the headline must not hint at that (consent stays voluntary).
        Assert.Equal("Readiness status not available", result.Reasons[0]);
        Assert.Equal("Wellness: building baseline (10/14 entries)", result.Domains[0].Reason);
        Assert.Equal("HRV: not available", result.Domains[1].Reason);
    }

    [Fact]
    public void Building_baselines_say_not_enough_data()
    {
        var building = new HrvResult(MetricAvailability.BuildingBaseline, new(2, 3, "values"), new(10, 28, "values"),
            null, null, null, null, null, null, null, null, true, null, null);
        var result = ReadinessEngine.Assess(Wellness(null), building, Cmj(0), Load(), Config);
        Assert.Equal("Not enough data today for a readiness status", result.Reasons[0]);
        Assert.Equal("HRV: building baseline (10/28 values)", result.Domains[1].Reason);
    }

    [Fact]
    public void Hrv_above_band_is_a_check_context_note_that_does_not_change_the_status()
    {
        // Not green (higher HRV isn't automatically better) and not a warning: a "check context" note, no penalty.
        var result = ReadinessEngine.Assess(Wellness(0), Hrv(1.6, HrvBandPosition.Above), Cmj(0), Load(), Config);
        var hrv = result.Domains.Single(d => d.Domain == ReadinessDomain.Hrv);
        Assert.Equal(DomainLevel.Context, hrv.Level);
        Assert.Equal(0, hrv.BadDirectionDeviation);
        Assert.Equal(ReadinessStatus.Ready, result.Status);
        Assert.Equal(["HRV 7-day average above normal range: check context"], result.Reasons);
        Assert.Equal(100m, result.Index!.Index);
    }

    [Fact]
    public void Hrv_inside_its_band_costs_nothing_and_small_wellness_dips_say_why_they_cost_points()
    {
        // HRV −0.8 SWC is inside the band (the band IS the smallest worthwhile change) → no penalty.
        // Wellness −0.5 SD is within the usual range but still costs 5.0 under the brief's formula, and its text says so.
        var result = ReadinessEngine.Assess(Wellness(-0.5), Hrv(-0.8, HrvBandPosition.Within), Cmj(0), Load(), Config);
        var steps = result.Index!.Steps;
        Assert.Equal(0m, steps.Single(s => s.Key == "hrv").Penalty);
        Assert.Equal("HRV 7-day average within normal range", steps.Single(s => s.Key == "hrv").Evidence);
        Assert.Equal(5.0m, steps.Single(s => s.Key == "wellness").Penalty);
        Assert.Equal("wellness z -0.50 (within usual range; small dips still count in the summary)", steps.Single(s => s.Key == "wellness").Evidence);
        Assert.Equal(["SD", "SWC", "SD", "flags"], steps.Select(s => s.Unit));
    }

    [Fact]
    public void Low_rpe_compliance_says_load_was_not_assessed()
    {
        var empty = DailyLoadSeries.Build([], Day(1), Day(1), Config);
        var acwr = AcuteChronic.EwmaRatio(empty, Config);
        var lowCompliance = new LoadSummary(empty, acwr, acwr, WeeklyLoad.WeekChange(empty), WeeklyLoad.MonotonyAndStrain(empty), 72, true, []);
        var result = ReadinessEngine.Assess(Wellness(0), Hrv(0), Cmj(0), lowCompliance, Config);
        Assert.Equal("load not assessed: RPE compliance 72%", result.Index!.Steps.Single(s => s.Key == "load").Evidence);
    }

    [Fact]
    public void Load_without_consent_is_not_available_never_reassuring()
    {
        var notConsented = LoadAnalysis.Analyse([], Day(1), Day(30), Config, consented: false);
        var result = ReadinessEngine.Assess(Wellness(0), Hrv(0), Cmj(0), notConsented, Config);
        Assert.Equal("load: not available", result.Index!.Steps.Single(s => s.Key == "load").Evidence);
    }

    [Fact]
    public void Cmj_within_noise_is_green_and_costs_nothing()
    {
        var result = ReadinessEngine.Assess(Wellness(0), Hrv(0), Cmj(-1.4, withinNoise: true), Load(), Config);
        var cmj = result.Domains.Single(d => d.Domain == ReadinessDomain.Cmj);
        Assert.Equal(DomainLevel.Green, cmj.Level);
        Assert.Equal(0, cmj.BadDirectionDeviation);
        Assert.Equal("CMJ change within noise", cmj.Reason);
    }

    [Fact]
    public void Waterfall_bars_sum_exactly_to_the_index()
    {
        // Wellness z −1.234 → 10 × 1.234 = 12.34 → 12.3
        // HRV −1.77 SWC (below band) → 10 × 1.77 = 17.7
        // CMJ −2.1213 SD → 8 × 2.1213 = 16.97 → 17.0
        // Load: 2 flags → 6 × 2 = 12.0
        // Index = 100 − (12.3 + 17.7 + 17.0 + 12.0) = 41.0
        var result = ReadinessEngine.Assess(Wellness(-1.234), Hrv(-1.77, HrvBandPosition.Below), Cmj(-2.1213),
            Load(LoadFlagKind.RapidIncrease, LoadFlagKind.WeekChange), Config);
        var index = result.Index!;

        Assert.Equal([12.3m, 17.7m, 17.0m, 12.0m], index.Steps.Select(s => s.Penalty));
        Assert.Equal(41.0m, index.Index);
        Assert.Equal(index.Index, index.Start - index.Steps.Sum(s => s.Penalty));
        Assert.Equal("Summary of today's signals, not a prediction", ReadinessIndexResult.Label);
        Assert.All(index.Steps, s => Assert.Contains(s.MetricKey, MetricCatalog.All.Select(m => m.Key)));
        Assert.Equal(ReadinessStatus.Flag, result.Status);
        Assert.Equal("clear decrease in CMJ (-5.3%)", result.Domains[2].Reason);
    }

    [Fact]
    public void Deviations_are_capped_at_three_and_the_index_never_drops_below_zero()
    {
        // Every domain far beyond 3 SD and all three load flags: 30 + 30 + 24 + 18 = 102 → floor bar of −2 → index 0.
        var result = ReadinessEngine.Assess(Wellness(-5), Hrv(-6, HrvBandPosition.Below), Cmj(-9),
            Load(LoadFlagKind.RapidIncrease, LoadFlagKind.WeekChange, LoadFlagKind.Monotony), Config);
        var index = result.Index!;

        Assert.All(index.Steps.Take(4), s => Assert.True(s.DeviationUsed <= 3));
        Assert.Equal("floor", index.Steps[^1].Key);
        Assert.Equal("points", index.Steps[^1].Unit);
        Assert.Equal(0m, index.Index);
        Assert.Equal(index.Index, index.Start - index.Steps.Sum(s => s.Penalty));
        Assert.Contains("monotony 2.4 (above the 2.0 heuristic)", result.Reasons);
    }
}

public class AthleteDayTests
{
    [Fact]
    public void Runs_the_whole_engine_for_one_athlete()
    {
        // 35 days: steady training, daily check-ins, HRV and weekly CMJ; the last morning is clearly worse than usual.
        var sessions = Sessions([.. Repeat([0, 400, 500, 300, 200, 700, 100], 5)]);
        var wellness = Enumerable.Range(1, 35)
            .Select(d => d < 35 ? new WellnessAnswer(Day(d), 4, d % 2 == 0 ? 4 : 3, 4, 4, 4) : new WellnessAnswer(Day(d), 2, 2, 2, 3, 3))
            .ToList();
        var hrv = Enumerable.Range(1, 35).Select(d => new HrvReadingInput(Day(d), d % 2 == 0 ? 4.2 : 4.0, 50)).ToList();
        var cmj = Enumerable.Range(0, 5).Select(w => new CmjTestInput(Day(5 + 7 * w), 40 + w % 2, null)).ToList();
        var input = new AthleteAnalyticsInput(Day(1), sessions, wellness, hrv, cmj, WellnessAndHrvConsented: true, PerformanceConsented: true);

        var day = AthleteDay.Analyse(input, Day(35), Config);

        Assert.Equal(Day(35), day.AsOf);
        Assert.Equal(35, day.Load.Daily.Count);
        Assert.Equal(MetricAvailability.Available, day.Load.AcwrEwma.Availability);
        Assert.Equal(MetricAvailability.Available, day.Wellness.Availability);
        Assert.True(day.Wellness.WellnessZ < -2);
        Assert.Equal(MetricAvailability.Available, day.Hrv.Availability);
        Assert.Equal(MetricAvailability.Available, day.Cmj.Availability);
        Assert.Equal(ReadinessStatus.Flag, day.Readiness.Status);
        Assert.NotNull(day.Readiness.Index);
    }
}
