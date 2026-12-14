using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Rtp;

namespace Redline.Analytics.Tests;

/// <summary>Return-to-play live values (brief §4.7), each against the athlete's own pre-injury value. Hand-calculated.</summary>
public class RtpCriteriaTests
{
    private static readonly AnalyticsConfig Config = AnalyticsConfig.Default;
    private static readonly DateOnly Injury = new(2026, 9, 23);
    private static DateOnly Day(int offset) => Injury.AddDays(offset);

    [Fact]
    public void Max_speed_counts_only_sessions_after_the_injury_day_inside_the_14_day_window()
    {
        RtpSessionInput[] sessions =
        [
            new(Day(-2), false, 60, 9.10, 500),  // before the injury: never counts
            new(Day(0), false, 20, 8.90, 100),   // the injury day itself: doesn't count
            new(Day(3), false, 40, 8.70, 150),   // after the injury, but outside the window on day 20 (window starts day 7)
            new(Day(10), false, 50, 8.55, 300),
            new(Day(15), false, 50, 8.10, 200),
        ];
        var value = RtpCriteria.MaxSpeedPctOfMss(sessions, 9.0, Injury, Day(20), Config);
        // Best in days 7–20 = 8.55 m/s; 8.55 / 9.0 × 100 = 95.0 %.
        Assert.Equal(95.0, value.Percent!.Value, 6);
        Assert.Equal((8.55, 9.0, Day(10)), (value.Current!.Value, value.Reference!.Value, value.CurrentOn!.Value));

        Assert.Equal("no maximal sprint speed test before the injury", RtpCriteria.MaxSpeedPctOfMss(sessions, null, Injury, Day(20), Config).Missing);
        var early = RtpCriteria.MaxSpeedPctOfMss(sessions, 9.0, Injury, Day(1), Config);
        Assert.Null(early.Percent);
        Assert.Contains("no GPS session", early.Missing);
    }

    [Fact]
    public void Hsr_is_the_best_session_against_the_mean_per_90_of_the_last_five_full_matches()
    {
        RtpSessionInput[] sessions =
        [
            new(Day(-60), true, 90, 9.0, 700),   // 6th-last full match: left out
            new(Day(-50), true, 90, 9.0, 800),
            new(Day(-40), true, 90, 9.0, 600),
            new(Day(-30), true, 60, 9.0, 300),   // 60 minutes: not a full match, left out
            new(Day(-20), true, 90, 9.0, 900),
            new(Day(-10), true, 90, 9.0, 750),
            new(Day(-3), true, 75, 9.0, 500),    // 75 minutes: full; per 90 = 500 × 90 / 75 = 600 m
            new(Day(12), false, 70, 8.4, 629),
            new(Day(14), false, 70, 8.4, 500),
        ];
        var value = RtpCriteria.HsrPctOfMatchDemand(sessions, Injury, Day(16), Config);
        // Last 5 full matches per 90: 800, 600, 900, 750, 600 → mean 730 m. Best session 629 m → 629 / 730 × 100 = 86.1644 %.
        Assert.Equal(730, value.Reference!.Value, 6);
        Assert.Equal(86.1644, value.Percent!.Value, 4);

        Assert.Null(value.Basis);                            // full matches: no fallback

        var noMatches = RtpCriteria.HsrPctOfMatchDemand([.. sessions.Where(s => !s.IsMatch)], Injury, Day(16), Config);
        Assert.Null(noMatches.Percent);
        Assert.Contains("no match of ≥ 60 min", noMatches.Missing);
    }

    [Fact]
    public void Without_a_full_match_the_hsr_demand_falls_back_to_matches_of_60_minutes_and_says_so()
    {
        RtpSessionInput[] sessions =
        [
            new(Day(-30), true, 45, 9.0, 400),   // 45 minutes: below the fallback, left out
            new(Day(-20), true, 60, 9.0, 300),   // per 90 = 300 × 90 / 60 = 450 m
            new(Day(-10), true, 72, 9.0, 480),   // per 90 = 480 × 90 / 72 = 600 m
            new(Day(12), false, 70, 8.4, 420),
        ];
        var value = RtpCriteria.HsrPctOfMatchDemand(sessions, Injury, Day(16), Config);
        // Demand = (450 + 600) / 2 = 525 m. Best session 420 m → 420 / 525 × 100 = 80 %.
        Assert.Equal(525, value.Reference!.Value, 6);
        Assert.Equal(80, value.Percent!.Value, 6);
        Assert.Contains("2 match(es) of ≥ 60 min", value.Basis);
    }

    [Fact]
    public void Chronic_load_is_todays_chronic_ewma_against_the_day_before_the_injury()
    {
        // 28 days of 300 AU up to the day before the injury: chronic seed = mean of the first 28 days = 300 AU/day.
        // Then 14 days of 0 AU: chronic = 300 × (1 − 2/29)^14 = 300 × (27/29)^14 = 110.316… → 36.7721 %.
        var daily = Enumerable.Range(-28, 28 + 14).Select(i => new DailyLoad(Day(i), i < 0 ? 300 : 0, i < 0 ? 1 : 0, 0)).ToList();
        var value = RtpCriteria.ChronicLoadPctOfPreInjury(daily, Injury, Day(13), Config);
        Assert.Equal(300, value.Reference!.Value, 6);
        Assert.Equal(36.7721, value.Percent!.Value, 3);

        var curve = RtpCriteria.ChronicCurve(daily, Day(-1), Config);
        Assert.Equal(15, curve.Count);                       // day −1 to day 13
        Assert.Equal(300, curve[0].ChronicAu, 6);

        // Fewer than 28 days of load before the injury: no reference, so no percentage.
        var shortHistory = RtpCriteria.ChronicLoadPctOfPreInjury(daily.Skip(5).ToList(), Injury, Day(13), Config);
        Assert.Null(shortHistory.Percent);
        Assert.Contains("28 days", shortHistory.Missing);
    }

    [Fact]
    public void Cmj_uses_the_mean_of_the_last_four_tests_before_the_injury()
    {
        CmjTestInput[] tests =
        [
            new(Day(-35), 40, null), new(Day(-28), 41, null), new(Day(-21), 39, null), new(Day(-14), 42, null), new(Day(-7), 38, null),
            new(Day(0), 30, null),                                                // the injury day itself: not "since" the injury
            new(Day(20), 37, null), new(Day(27), 38, null),
        ];
        var value = RtpCriteria.CmjPctOfPreInjury(tests, Injury, Day(30), Config);
        // Last 4 before the injury: 41, 39, 42, 38 → 40.0 cm. Latest since: 38 cm → 95.0 %.
        Assert.Equal((40.0, 38.0, 95.0), (value.Reference!.Value, value.Current!.Value, value.Percent!.Value));

        var notYet = RtpCriteria.CmjPctOfPreInjury(tests, Injury, Day(10), Config);
        Assert.Null(notYet.Percent);
        Assert.Equal(40.0, notYet.Reference);
        Assert.Equal("no jump test since the injury", notYet.Missing);
    }
}
