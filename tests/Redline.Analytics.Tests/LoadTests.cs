using Redline.Analytics.Load;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

public class SessionRpeTests
{
    [Fact]
    public void Srpe_load_is_rpe_times_minutes()
    {
        // Haddad et al. 2017 worked example: RPE 4 × 87 min = 348 AU.
        Assert.Equal(348, SessionRpe.Load(4, 87));
    }

    [Theory]
    [InlineData(-1, 60)]
    [InlineData(11, 60)]
    [InlineData(5, 0)]
    public void Invalid_rpe_or_duration_is_rejected(int rpe, int minutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SessionRpe.Load(rpe, minutes));
    }
}

public class DailyLoadSeriesTests
{
    [Fact]
    public void Rest_days_are_zero_and_sessions_on_one_day_are_summed()
    {
        // Day 1: 60 min @ RPE 5 (300) + 30 min @ RPE 4 (120) = 420. Day 2: no session = rest day = 0. Day 3: 50 × 6 = 300.
        var sessions = new[]
        {
            new SessionLoadInput(Day(1), 60, 5),
            new SessionLoadInput(Day(1), 30, 4),
            new SessionLoadInput(Day(3), 50, 6),
        };
        var series = DailyLoadSeries.Build(sessions, Day(1), Day(3), Config);

        Assert.Equal([420.0, 0.0, 300.0], series.Select(d => d.LoadAu));
        Assert.Equal(2, series[0].RatedSessions);
        Assert.True(series[1].IsRestDay);
        Assert.False(series[0].IsRestDay);
    }

    [Fact]
    public void A_missing_rpe_is_imputed_from_the_squad_in_the_same_session_times_the_athletes_duration()
    {
        // Day 1 rated (60 × 5). Day 2: 70 min, no RPE; squad mates in that session rated a median of 7 → 7 × 70 = 490 AU.
        var sessions = new[]
        {
            new SessionLoadInput(Day(1), 60, 5),
            new SessionLoadInput(Day(2), 70, null, SessionMedianRpe: 7),
        };
        var day2 = DailyLoadSeries.Build(sessions, Day(1), Day(2), Config)[^1];

        Assert.Equal(490, day2.LoadAu);
        Assert.Equal(1, day2.ImputedSessions);
        Assert.Equal(0, day2.RatedSessions);
        Assert.False(day2.IsRestDay);
    }

    [Fact]
    public void Without_a_squad_value_the_athletes_own_28_day_median_rpe_is_used_never_future_data()
    {
        // Own RPEs before day 4: 4, 6, 5 → median 5. Day 4: 60 min, no RPE, no squad value → 5 × 60 = 300 AU.
        var sessions = new[]
        {
            new SessionLoadInput(Day(1), 60, 4),
            new SessionLoadInput(Day(2), 80, 6),
            new SessionLoadInput(Day(3), 100, 5),
            new SessionLoadInput(Day(4), 60, null),
        };
        Assert.Equal(300, DailyLoadSeries.Build(sessions, Day(1), Day(4), Config)[^1].LoadAu);

        // Day 1 has no rating, no squad value and nothing before it. A later rating must NOT leak back in time:
        // the load is unknown (0) but the session stays marked as imputed.
        var first = new[] { new SessionLoadInput(Day(1), 60, null), new SessionLoadInput(Day(2), 50, 4) };
        var day1 = DailyLoadSeries.Build(first, Day(1), Day(2), Config)[0];
        Assert.Equal(0, day1.LoadAu);
        Assert.Equal(1, day1.ImputedSessions);
    }

    [Fact]
    public void Sessions_outside_the_history_window_are_ignored_and_an_empty_window_gives_no_days()
    {
        var sessions = new[] { new SessionLoadInput(Day(1), 60, 5), new SessionLoadInput(Day(10), 60, 5) };
        Assert.Equal([0.0, 0.0], DailyLoadSeries.Build(sessions, Day(2), Day(3), Config).Select(d => d.LoadAu));
        Assert.Empty(DailyLoadSeries.Build(sessions, Day(5), Day(4), Config));
    }
}

public class EwmaTests
{
    [Theory]
    [InlineData(7, 0.25)]          // 2 / (7 + 1)
    [InlineData(28, 0.0689655172)] // 2 / (28 + 1)
    [InlineData(3, 0.5)]           // 2 / (3 + 1)
    public void Lambda_is_two_over_n_plus_one(int windowDays, double expected)
    {
        Assert.Equal(expected, Ewma.Lambda(windowDays), 9);
    }

    [Fact]
    public void Lambda_needs_a_positive_window()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ewma.Lambda(0));
    }

    [Fact]
    public void Small_hand_example_with_n_3()
    {
        // N = 3 → λ = 0.5. Loads 300, 0, 600, 300, 900.
        // Day 3 (seed) = mean(300, 0, 600) = 300.
        // Day 4 = 300 × 0.5 + 0.5 × 300 = 300.
        // Day 5 = 900 × 0.5 + 0.5 × 300 = 600.
        var series = Ewma.Series([300, 0, 600, 300, 900], 3);
        Assert.Equal([null, null, 300.0, 300.0, 600.0], series);
    }

    [Fact]
    public void Fewer_days_than_the_window_gives_no_values()
    {
        Assert.All(Ewma.Series([100, 200], 7), v => Assert.Null(v));
    }
}

/// <summary>
/// The 35-day worked example (spreadsheet-style). Weeks 1–4 repeat 0, 400, 500, 300, 200, 700, 100 (2,200 AU/week);
/// week 5 is 0, 600, 700, 450, 300, 900, 150 (3,100 AU). Values computed independently with exact fractions:
///
///   day | load | acute EWMA (N=7) | chronic EWMA (N=28)
///     7 |  100 |   314.2857 (seed = mean of days 1–7)
///    28 |  100 |   322.3025       |   314.2857 (seed = mean of days 1–28)
///    29 |    0 |   241.7269       |   292.6108
///    30 |  600 |   331.2952       |   313.8101
///    31 |  700 |   423.4714       |   340.4439
///    32 |  450 |   430.1035       |   347.9995
///    33 |  300 |   397.5776       |   344.6892
///    34 |  900 |   523.1832       |   382.9865
///    35 |  150 |   429.8874       |   366.9184   → ACWR (EWMA) = 429.8874 / 366.9184 = 1.1716
///
///   Uncoupled: acute = 3,100; chronic = (2,200 × 3) / 3 = 2,200 AU/week → U = 1.4091 (coupled equivalent 4U/(U+3) = 1.2784)
///   Week change = (3,100 − 2,200) / 2,200 × 100 = 40.91%
///   Week 5 monotony: mean 442.8571, sample SD 316.7920 → 1.3979; strain = 3,100 × 1.3979 = 4,333.62
/// </summary>
public class ThirtyFiveDayWorkedExampleTests
{
    private static readonly int[] BaseWeek = [0, 400, 500, 300, 200, 700, 100];
    private static readonly int[] SpikeWeek = [0, 600, 700, 450, 300, 900, 150];
    private static readonly IReadOnlyList<DailyLoad> Series = TestData.Series([.. Repeat(BaseWeek, 4), .. SpikeWeek]);

    [Fact]
    public void Ewma_series_matches_the_worked_table()
    {
        var loads = Series.Select(d => d.LoadAu).ToList();
        var acute = Ewma.Series(loads, 7);
        var chronic = Ewma.Series(loads, 28);

        Assert.Equal(314.2857, acute[6]!.Value, 4);
        Assert.Equal(322.3025, acute[27]!.Value, 4);
        Assert.Equal(314.2857, chronic[27]!.Value, 4);
        Assert.Equal(313.8101, chronic[29]!.Value, 4);
        Assert.Equal(523.1832, acute[33]!.Value, 4);
        Assert.Equal(429.8874, acute[34]!.Value, 4);
        Assert.Equal(366.9184, chronic[34]!.Value, 4);
    }

    [Fact]
    public void Acwr_by_both_methods()
    {
        var ewma = AcuteChronic.EwmaRatio(Series, Config);
        Assert.Equal(MetricAvailability.Available, ewma.Availability);
        Assert.Equal(AcwrMethod.Ewma, ewma.Method);
        Assert.Equal(1.1716, ewma.Ratio!.Value, 4);
        Assert.Equal(AcwrBand.Typical, ewma.Band);

        var uncoupled = AcuteChronic.UncoupledRolling(Series, Config);
        Assert.Equal(AcwrMethod.UncoupledRolling, uncoupled.Method);
        Assert.Equal(3100, uncoupled.AcuteAu);
        Assert.Equal(2200, uncoupled.ChronicAu!.Value, 9);
        Assert.Equal(1.4091, uncoupled.Ratio!.Value, 4);
        Assert.Null(uncoupled.Band); // no published band for the uncoupled view
    }

    [Fact]
    public void Week_change_monotony_and_strain()
    {
        var change = WeeklyLoad.WeekChange(Series);
        Assert.Equal(3100, change.ThisWeekAu);
        Assert.Equal(2200, change.PreviousWeekAu);
        Assert.Equal(40.9091, change.ChangePct!.Value, 4);

        var monotony = WeeklyLoad.MonotonyAndStrain(Series);
        Assert.Equal(442.8571, monotony.MeanDailyAu, 4);
        Assert.Equal(316.7920, monotony.SdDailyAu!.Value, 4);
        Assert.Equal(1.3979, monotony.Monotony!.Value, 4);
        Assert.Equal(4333.62, monotony.StrainAu!.Value, 2);
    }
}

public class AcuteChronicTests
{
    [Fact]
    public void The_series_for_the_chart_gives_exactly_the_ratio_of_each_day()
    {
        // Two months of made-up loads with rest days and an empty month in the middle (chronic load reaching 0 → no ratio).
        var random = new Random(7);
        var daily = Enumerable.Range(1, 110).Select(d => new DailyLoad(Day(1).AddDays(d - 1), d is > 40 and < 75 || random.Next(4) == 0 ? 0 : random.Next(100, 900), 1, 0)).ToList();
        var series = AcuteChronic.RatioSeries(daily, Config);

        Assert.Equal(daily.Count, series.Count);
        for (int day = 0; day < daily.Count; day++)
        {
            var upToThatDay = daily.Take(day + 1).ToList();
            Assert.Equal(AcuteChronic.EwmaRatio(upToThatDay, Config).Ratio, series[day].Ewma);
            Assert.Equal(AcuteChronic.UncoupledRolling(upToThatDay, Config).Ratio, series[day].Uncoupled);
        }
        Assert.Null(series[26].Ewma);     // 27 days: still building the baseline
        Assert.NotNull(series[27].Ewma);  // 28 days
        Assert.Null(series[73].Uncoupled); // three empty weeks before an empty week
    }

    [Fact]
    public void Clean_spike_is_a_rapid_increase_hand_calculated_in_closed_form()
    {
        // 28 days at 200 AU then 7 days at 600 AU. Both EWMAs sit at 200 on day 28, then close the gap geometrically:
        //   acute   = 600 − 400 × 0.75⁷      = 546.6064
        //   chronic = 600 − 400 × (27/29)⁷   = 357.4393   → ratio 1.5292 (> 1.5: rapid increase — review)
        var series = TestData.Series([.. Enumerable.Repeat(200, 28), .. Enumerable.Repeat(600, 7)]);
        var result = AcuteChronic.EwmaRatio(series, Config);

        Assert.Equal(546.6064, result.AcuteAu!.Value, 4);
        Assert.Equal(357.4393, result.ChronicAu!.Value, 4);
        Assert.Equal(1.5292, result.Ratio!.Value, 4);
        Assert.Equal(AcwrBand.RapidIncrease, result.Band);
    }

    [Fact]
    public void Ratio_is_suppressed_until_28_days_of_history()
    {
        var result = AcuteChronic.EwmaRatio(TestData.Series([.. Enumerable.Repeat(300, 27)]), Config);
        Assert.Equal(MetricAvailability.BuildingBaseline, result.Availability);
        Assert.Null(result.Ratio);
        Assert.Equal(27, result.History.Have);
        Assert.Equal(1, result.History.Remaining); // "unlocks in 1 day"

        var uncoupled = AcuteChronic.UncoupledRolling(TestData.Series([.. Enumerable.Repeat(300, 27)]), Config);
        Assert.Equal(MetricAvailability.BuildingBaseline, uncoupled.Availability);
    }

    [Fact]
    public void Zero_chronic_load_is_not_applicable_never_infinity()
    {
        var allRest = TestData.Series([.. Enumerable.Repeat(0, 28)]);
        Assert.Equal(MetricAvailability.NotApplicable, AcuteChronic.EwmaRatio(allRest, Config).Availability);
        Assert.Null(AcuteChronic.EwmaRatio(allRest, Config).Ratio);

        var restThenWeek = TestData.Series([.. Enumerable.Repeat(0, 21), .. Enumerable.Repeat(300, 7)]);
        var uncoupled = AcuteChronic.UncoupledRolling(restThenWeek, Config);
        Assert.Equal(MetricAvailability.NotApplicable, uncoupled.Availability);
        Assert.Null(uncoupled.Ratio);
    }

    [Theory]
    [InlineData(0.79, AcwrBand.BelowTypical)]
    [InlineData(0.80, AcwrBand.Typical)]
    [InlineData(1.30, AcwrBand.Typical)]
    [InlineData(1.31, AcwrBand.AboveTypical)]
    [InlineData(1.50, AcwrBand.AboveTypical)]
    [InlineData(1.51, AcwrBand.RapidIncrease)]
    public void Bands_follow_gabbett_2016_edges(double ratio, AcwrBand expected)
    {
        Assert.Equal(expected, AcuteChronic.Classify(ratio, Config));
    }

    [Theory]
    // Research notes §2.3: U = 1.5 → 1.33; U = 2.0 → 1.60; U = 1 → 1.
    [InlineData(1.5, 1.3333)]
    [InlineData(2.0, 1.6)]
    [InlineData(1.0, 1.0)]
    public void Coupled_equivalent_of_an_uncoupled_ratio(double uncoupled, double coupled)
    {
        Assert.Equal(coupled, AcuteChronic.CoupledFromUncoupled(uncoupled), 4);
    }
}

public class WeeklyLoadTests
{
    [Fact]
    public void Week_change_needs_14_days_and_a_non_zero_previous_week()
    {
        var short13 = WeeklyLoad.WeekChange(TestData.Series([.. Enumerable.Repeat(100, 13)]));
        Assert.Equal(MetricAvailability.BuildingBaseline, short13.Availability);
        Assert.Null(short13.ChangePct);

        var fromZero = WeeklyLoad.WeekChange(TestData.Series([.. Enumerable.Repeat(0, 7), .. Enumerable.Repeat(100, 7)]));
        Assert.Equal(MetricAvailability.NotApplicable, fromZero.Availability);
        Assert.Null(fromZero.ChangePct);
    }

    [Fact]
    public void Monotony_is_na_when_all_seven_days_are_identical_and_needs_seven_days()
    {
        // SD = 0 → monotony would be ∞: report n/a instead.
        var flat = WeeklyLoad.MonotonyAndStrain(TestData.Series([.. Enumerable.Repeat(600, 7)]));
        Assert.Equal(MetricAvailability.NotApplicable, flat.Availability);
        Assert.Null(flat.Monotony);
        Assert.Null(flat.StrainAu);
        Assert.Equal(4200, flat.WeeklyLoadAu);

        var sixDays = WeeklyLoad.MonotonyAndStrain(TestData.Series([.. Enumerable.Repeat(300, 6)]));
        Assert.Equal(MetricAvailability.BuildingBaseline, sixDays.Availability);
        Assert.Equal(300, sixDays.MeanDailyAu);

        var none = WeeklyLoad.MonotonyAndStrain([]);
        Assert.Equal(0, none.MeanDailyAu);
    }
}

public class LoadAnalysisTests
{
    [Fact]
    public void Spike_raises_rapid_increase_and_week_change_flags_but_not_monotony_when_sd_is_zero()
    {
        // Same clean spike as above: ratio 1.53 (> 1.5), week change (4,200 − 1,400) / 1,400 = +200% (> 15%),
        // monotony n/a (seven identical days), so it can't raise a flag.
        var sessions = Sessions([.. Enumerable.Repeat(200, 28), .. Enumerable.Repeat(600, 7)]);
        var summary = LoadAnalysis.Analyse(sessions, Day(1), Day(35), Config, consented: true);

        Assert.Equal(100, summary.RpeCompliancePct);
        Assert.False(summary.IsLowCompliance);
        Assert.Equal([LoadFlagKind.RapidIncrease, LoadFlagKind.WeekChange], summary.Flags.Select(f => f.Kind));
        Assert.Equal(200, summary.Flags[1].Value, 9);
        Assert.Equal(15, summary.Flags[1].Threshold);
    }

    [Fact]
    public void Monotony_flag_is_raised_above_the_heuristic()
    {
        // Last 7 days 500, 520, 480, 500, 510, 490, 500: mean 500, sample SD 12.91 → monotony 38.7 (> 2.0).
        int[] loads = [.. Enumerable.Repeat(500, 28), 500, 520, 480, 500, 510, 490, 500];
        var summary = LoadAnalysis.Analyse(Sessions(loads), Day(1), Day(loads.Length), Config, consented: true);
        var flag = Assert.Single(summary.Flags);
        Assert.Equal(LoadFlagKind.Monotony, flag.Kind);
        Assert.True(flag.Value > 2.0);
    }

    [Fact]
    public void Low_rpe_compliance_greys_out_the_ratios_and_raises_no_flags()
    {
        // 28 rated days at 200, then a spike week where 6 of 7 sessions have no RPE:
        // compliance over the last 28 days = 22 / 28 = 78.6% (< 80%) → greyed out, no flags.
        var sessions = Sessions([.. Enumerable.Repeat(200, 28)]);
        sessions.Add(new SessionLoadInput(Day(29), 120, 5));
        for (int day = 30; day <= 35; day++)
        {
            sessions.Add(new SessionLoadInput(Day(day), 120, null));
        }
        var summary = LoadAnalysis.Analyse(sessions, Day(1), Day(35), Config, consented: true);

        Assert.Equal(22 * 100.0 / 28, summary.RpeCompliancePct, 6);
        Assert.True(summary.IsLowCompliance);
        Assert.Empty(summary.Flags);
        Assert.Equal(MetricAvailability.Available, summary.AcwrEwma.Availability); // still computed, shown greyed
    }

    [Fact]
    public void Without_performance_consent_every_load_metric_is_not_consented()
    {
        var summary = LoadAnalysis.Analyse(Sessions([.. Enumerable.Repeat(200, 28), .. Enumerable.Repeat(600, 7)]), Day(1), Day(35), Config, consented: false);
        Assert.Empty(summary.Daily);
        Assert.Empty(summary.Flags);
        Assert.Equal(MetricAvailability.NotConsented, summary.AcwrEwma.Availability);
        Assert.Equal(MetricAvailability.NotConsented, summary.AcwrUncoupled.Availability);
        Assert.Equal(MetricAvailability.NotConsented, summary.WeekChange.Availability);
        Assert.Equal(MetricAvailability.NotConsented, summary.Monotony.Availability);
    }

    [Fact]
    public void No_sessions_counts_as_full_compliance()
    {
        var summary = LoadAnalysis.Analyse([], Day(1), Day(30), Config, consented: true);
        Assert.Equal(100, summary.RpeCompliancePct);
        Assert.Equal(MetricAvailability.NotApplicable, summary.AcwrEwma.Availability);
    }
}
