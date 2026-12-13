using Redline.Domain;
using Redline.Seeder.Model;

namespace Redline.Seeder.Tests;

public class FitnessFatigueModelTests
{
    [Fact]
    public void Steady_load_keeps_the_balance_at_zero()
    {
        var model = new FitnessFatigueModel(typicalDailyLoadAu: 300);
        for (int day = 0; day < 100; day++)
        {
            model.Advance(300);
        }
        Assert.Equal(0, model.FatigueBalance, 9);
    }

    [Fact]
    public void A_spike_raises_the_balance_and_rest_brings_it_back_down()
    {
        var model = new FitnessFatigueModel(typicalDailyLoadAu: 200);
        model.Advance(900);
        double afterSpike = model.FatigueBalance;
        Assert.True(afterSpike > 0.3);

        for (int day = 0; day < 10; day++)
        {
            model.Advance(0); // rest days are load 0
        }
        Assert.True(model.FatigueBalance < afterSpike);
        Assert.True(model.FatigueBalance < 0); // fresher than usual after a lay-off
    }

    [Fact]
    public void Components_decay_with_their_time_constants()
    {
        // Hand-calculated: fatigue after one day with no load = fatigue × e^(−1/7).
        var model = new FitnessFatigueModel(typicalDailyLoadAu: 100);
        double fatigueBefore = model.Fatigue;
        double fitnessBefore = model.Fitness;
        model.Advance(0);
        Assert.Equal(fatigueBefore * Math.Exp(-1.0 / 7), model.Fatigue, 9);
        Assert.Equal(fitnessBefore * Math.Exp(-1.0 / 42), model.Fitness, 9);
    }
}

public class FixtureCalendarTests
{
    private static readonly FixtureCalendar Calendar = new(new DateOnly(2026, 7, 23), 140);

    private static MatchDayCode CodeOn(int year, int month, int day) =>
        Calendar.Days.Single(d => d.Date == new DateOnly(year, month, day)).Code;

    [Fact]
    public void Normal_week_runs_md_plus1_off_md_minus4_to_match()
    {
        // Week of Sat 2026-10-10 → Sat 2026-10-17 (no midweek fixture).
        Assert.Equal(MatchDayCode.MD, CodeOn(2026, 10, 10));
        Assert.Equal(MatchDayCode.MDPlus1, CodeOn(2026, 10, 11));
        Assert.Equal(MatchDayCode.MDPlus2, CodeOn(2026, 10, 12));
        Assert.Equal(MatchDayCode.MDMinus4, CodeOn(2026, 10, 13));
        Assert.Equal(MatchDayCode.MDMinus3, CodeOn(2026, 10, 14));
        Assert.Equal(MatchDayCode.MDMinus2, CodeOn(2026, 10, 15));
        Assert.Equal(MatchDayCode.MDMinus1, CodeOn(2026, 10, 16));
        Assert.Equal(MatchDayCode.MD, CodeOn(2026, 10, 17));
    }

    [Fact]
    public void Congested_week_has_no_day_off()
    {
        // Sat 2026-12-05, Wed 2026-12-09 (as-of): Sun MD+1, Mon MD-2, Tue MD-1, Wed MD.
        Assert.Equal(MatchDayCode.MD, CodeOn(2026, 12, 5));
        Assert.Equal(MatchDayCode.MDPlus1, CodeOn(2026, 12, 6));
        Assert.Equal(MatchDayCode.MDMinus2, CodeOn(2026, 12, 7));
        Assert.Equal(MatchDayCode.MDMinus1, CodeOn(2026, 12, 8));
        Assert.Equal(MatchDayCode.MD, CodeOn(2026, 12, 9));
        Assert.True(Calendar.Days[^1].IsMidweekMatch);
    }
}

/// <summary>The What-If planner's default templates must match the templates the season was generated with.</summary>
public class PlannerTemplateParityTests
{
    [Fact]
    public void Planner_templates_match_the_season_generator()
    {
        // Training templates only: the API sets the match templates from the season's own appearances.
        foreach (var season in Redline.Seeder.Model.SessionTemplates.All.Where(t => t.Type != Redline.Domain.SessionType.Match))
        {
            var planner = Assert.Single(Redline.Analytics.Planning.PlannerTemplates.All, t => t.Key == season.Key);
            Assert.Equal(season.DurationMin, planner.DurationMin);
            Assert.Equal(season.RpeMean, planner.Rpe);
            Assert.Equal(season.HsrShare, planner.HsrShareOfMatch);
            Assert.Equal(season.Type == Redline.Domain.SessionType.Match, planner.IsMatch);
        }
    }
}
