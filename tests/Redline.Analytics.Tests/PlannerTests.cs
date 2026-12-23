using Redline.Analytics.Load;
using Redline.Analytics.Planning;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

/// <summary>
/// What-If planner (brief §4.4). Worked example used below: 35 days at 300 AU/day, so both EWMAs sit at exactly 300
/// (the seed is the mean of the first N days, and a constant series stays constant) and the ratio is 1.00.
/// </summary>
public class PlannerTests
{
    private static readonly int[] Steady300 = Enumerable.Repeat(300, 35).ToArray();
    private static readonly DateOnly Today = Day(35);

    /// <summary>A planned session with load = AU (RPE 5 × AU/5 min), like TestData.Sessions.</summary>
    private static PlannedSessionInput Plan(int day, int loadAu, string key = "custom") =>
        new(Day(day), key, loadAu / 5, loadAu == 0 ? 0 : 5);

    [Fact]
    public void One_planned_day_moves_both_ewmas_by_hand()
    {
        // Day 36 planned at 600 AU:
        //   acute   = 0.25 × 600 + 0.75 × 300                 = 375
        //   chronic = (2/29) × 600 + (27/29) × 300 = 41.379 + 279.310 = 320.690
        //   ratio   = 375 / 320.690                            = 1.16935
        var result = LoadProjection.Project(Sessions(Steady300), Day1, Today, [Plan(36, 600)], Config, consented: true, historyDaysShown: 1);

        Assert.Equal(2, result.Days.Count);                     // today + the planned day
        var today = result.Days[0];
        Assert.False(today.IsPlanned);
        Assert.Equal(1.0, today.AcwrEwma!.Value, 9);
        var planned = result.Days[1];
        Assert.True(planned.IsPlanned);
        Assert.Equal("custom", planned.TemplateKey);
        Assert.Equal(600, planned.LoadAu);
        Assert.Equal(375, planned.AcuteEwmaAu!.Value, 9);
        Assert.Equal(300 * 27.0 / 29 + 600 * 2.0 / 29, planned.ChronicEwmaAu!.Value, 9);
        Assert.Equal(1.16935, planned.AcwrEwma!.Value, 5);
        Assert.Equal(600, result.PlannedLoadAu);
    }

    [Fact]
    public void A_heavy_plan_raises_the_rapid_increase_flag_on_day_3()
    {
        // 900 AU/day after a steady 300:
        //   day 1: acute 450,     chronic 0.06897×900 + 0.93103×300    = 341.38  → 1.318
        //   day 2: acute 562.5,   chronic 62.07 + 0.93103×341.38       = 379.91  → 1.481 (below the 1.5 review marker)
        //   day 3: acute 646.875, chronic 62.07 + 0.93103×379.91       = 415.78  → 1.556 (above)
        // Week change on day 1 already: (6×300 + 900) / (7×300) − 1 = +28.6% > 15%.
        var plan = Enumerable.Range(36, 7).Select(d => Plan(d, 900)).ToList();
        var result = LoadProjection.Project(Sessions(Steady300), Day1, Today, plan, Config, consented: true, historyDaysShown: 0);
        var days = result.Days;

        Assert.Equal(1.318, days[0].AcwrEwma!.Value, 3);
        Assert.Equal(1.481, days[1].AcwrEwma!.Value, 3);
        Assert.Equal(1.556, days[2].AcwrEwma!.Value, 3);
        Assert.DoesNotContain(days[1].Flags, f => f.Kind == LoadFlagKind.RapidIncrease);
        Assert.Contains(days[2].Flags, f => f.Kind == LoadFlagKind.RapidIncrease);
        Assert.Contains(days[0].Flags, f => f.Kind == LoadFlagKind.WeekChange);
        Assert.Equal(28.57, days[0].WeekChangePct!.Value, 2);
        Assert.Equal(7, result.FlaggedPlannedDays);
        Assert.Equal(5, result.RapidIncreasePlannedDays);                    // days 3–7 above 1.5
        Assert.Equal(7, result.AboveTypicalPlannedDays);                     // every day above 1.3 (day 1 is already 1.318)
        Assert.Equal(days.Max(d => d.AcwrEwma), result.PeakAcwrEwma);
    }

    [Fact]
    public void A_plan_that_matches_what_happened_reproduces_the_historical_numbers()
    {
        // The AC (brief §4.4): projection maths is the same code path as historical maths. Take 49 real days, cut
        // the last 7 off and plan them exactly as they happened: every planned day must equal today's analysis.
        int[] loads = [.. Repeat([400, 300, 0, 500, 350, 800, 100], 6), 450, 300, 600, 0, 700, 900, 120];
        var all = Sessions(loads);
        var history = all.Where(s => s.Date <= Day(42)).ToList();
        var plan = all.Where(s => s.Date > Day(42)).Select(s => new PlannedSessionInput(s.Date, "as-it-happened", s.DurationMin, s.Rpe!.Value)).ToList();

        var projected = LoadProjection.Project(history, Day1, Day(42), plan, Config, consented: true, historyDaysShown: 0);
        foreach (var day in projected.Days)
        {
            var actual = LoadAnalysis.Analyse(all, Day1, day.Date, Config, consented: true);
            Assert.Equal(actual.AcwrEwma.Ratio, day.AcwrEwma);
            Assert.Equal(actual.AcwrUncoupled.Ratio, day.AcwrUncoupled);
            Assert.Equal(actual.Monotony.Monotony, day.Monotony);
            Assert.Equal(actual.WeekChange.ChangePct, day.WeekChangePct);
            Assert.Equal(actual.Flags.Select(f => f.Kind), day.Flags.Select(f => f.Kind));
        }
    }

    [Fact]
    public void Missing_ratings_never_let_a_later_day_change_an_earlier_one()
    {
        // The projection builds the daily loads once and reads each day from that one series. That is only right if a
        // day's load never depends on later days, also when a rating is missing and filled in from the player's own past.
        int[] loads = [.. Repeat([400, 300, 0, 500, 350, 800, 100], 6)];
        var history = Sessions(loads).Select((s, i) => i % 5 == 4 ? s with { Rpe = null } : s).ToList();
        PlannedSessionInput[] plan = [Plan(43, 900), Plan(44, 0, "off"), Plan(45, 700)];
        List<SessionLoadInput> all = [.. history, .. plan.Where(p => p.DurationMin > 0).Select(p => new SessionLoadInput(p.Date, p.DurationMin, p.Rpe))];

        var projected = LoadProjection.Project(history, Day1, Day(42), plan, Config, consented: true, historyDaysShown: 21);

        Assert.Equal(24, projected.Days.Count); // 21 days of history and the 3 planned ones
        foreach (var day in projected.Days)
        {
            var onItsOwn = LoadAnalysis.Analyse(all, Day1, day.Date, Config, consented: true);
            Assert.Equal(onItsOwn.Daily[^1].LoadAu, day.LoadAu);
            Assert.Equal(onItsOwn.AcwrEwma.Ratio, day.AcwrEwma);
            Assert.Equal(onItsOwn.AcwrUncoupled.Ratio, day.AcwrUncoupled);
            Assert.Equal(onItsOwn.Flags, day.Flags);
        }
    }

    [Fact]
    public void Days_off_rest_and_guards()
    {
        var result = LoadProjection.Project(Sessions(Steady300), Day1, Today, [Plan(36, 0, "off")], Config, consented: true, historyDaysShown: 0);
        Assert.Equal(0, result.Days[0].LoadAu);                          // a day off is a rest day (0), not missing
        Assert.Equal(225, result.Days[0].AcuteEwmaAu!.Value, 9);          // 0.25 × 0 + 0.75 × 300

        var none = LoadProjection.Project(Sessions(Steady300), Day1, Today, [Plan(36, 600)], Config, consented: false);
        Assert.Equal(MetricAvailability.NotConsented, none.Availability);
        Assert.Empty(none.Days);

        Assert.Throws<ArgumentException>(() => LoadProjection.Project(Sessions(Steady300), Day1, Today, [Plan(35, 600)], Config, consented: true));

        // A new athlete: chronic load still building at the end of the plan (13 days + 7 = 20 of 28).
        var young = LoadProjection.Project(Sessions(Enumerable.Repeat(300, 13).ToArray()), Day1, Day(13),
            [.. Enumerable.Range(14, 7).Select(d => Plan(d, 300))], Config, consented: true);
        Assert.Equal(20, young.ChronicHistory.Have);
        Assert.False(young.ChronicHistory.IsMet);
        Assert.All(young.Days, d => Assert.Null(d.AcwrEwma));
        Assert.Null(young.PeakAcwrEwma);
    }

    [Fact]
    public void The_suggestion_swaps_one_training_day_for_a_lighter_template_and_says_why()
    {
        // A heavy week after a steady 300: MD-3 and MD-4 on alternate days around a Saturday match.
        var t = PlannerTemplates.All.ToDictionary(x => x.Key);
        PlannedSessionInput Use(int day, PlannerTemplate template) => new(Day(day), template.Key, template.DurationMin, template.Rpe);
        List<PlannedSessionInput> plan =
        [
            Use(36, t["md-3-high-intensity"]), Use(37, t["md-4-strength-ssg"]), Use(38, t["md-3-high-intensity"]),
            Use(39, t["match"]), Use(40, t["md+1-recovery"]), Use(41, t["md-4-strength-ssg"]), Use(42, t["md-3-high-intensity"]),
        ];
        var before = LoadProjection.Project(Sessions(Steady300), Day1, Today, plan, Config, consented: true, historyDaysShown: 0);
        Assert.False(PlanScore.Of(before).IsClear);

        var suggestion = PlannerSuggestion.Suggest(Sessions(Steady300), Day1, Today, plan, PlannerTemplates.All, Config);

        Assert.NotNull(suggestion);
        Assert.NotEqual("match", suggestion.FromTemplateKey);              // matches are never touched
        Assert.False(t[suggestion.ToTemplateKey].IsMatch);
        Assert.True(t[suggestion.ToTemplateKey].HsrShareOfMatch <= t[suggestion.FromTemplateKey].HsrShareOfMatch); // no extra HSR
        Assert.True(suggestion.ToLoadAu < suggestion.FromLoadAu);
        Assert.Equal(PlanScore.Of(before), suggestion.Before);
        Assert.True(suggestion.After.CompareTo(suggestion.Before) < 0);   // strictly better: fewer days above the bands first

        // The numbers it reports are what you get by applying it.
        var applied = plan.Select(p => p.Date == suggestion.Date ? Use(p.Date.DayNumber - Day1.DayNumber + 1, t[suggestion.ToTemplateKey]) : p).ToList();
        var after = LoadProjection.Project(Sessions(Steady300), Day1, Today, applied, Config, consented: true, historyDaysShown: 0);
        Assert.Equal(suggestion.After, PlanScore.Of(after));
        Assert.Equal(suggestion.PeakAcwrAfter, after.PeakAcwrEwma);

        // Deterministic: same input, same answer.
        Assert.Equal(suggestion, PlannerSuggestion.Suggest(Sessions(Steady300), Day1, Today, plan, PlannerTemplates.All, Config));
    }

    [Fact]
    public void No_suggestion_without_flags_or_when_no_swap_helps()
    {
        // A steady week: no flags, nothing to suggest.
        var easy = Enumerable.Range(36, 7).Select(d => Plan(d, 300)).ToList();
        Assert.Null(PlannerSuggestion.Suggest(Sessions(Steady300), Day1, Today, easy, PlannerTemplates.All, Config));

        // Last week was a spike and the whole plan is already off: the week-change flag comes from the past and fades
        // on its own; there is no training day left to lighten.
        int[] spike = [.. Enumerable.Repeat(100, 28), .. Enumerable.Repeat(600, 7)];
        var off = Enumerable.Range(36, 3).Select(d => Plan(d, 0, "off")).ToList();
        var projection = LoadProjection.Project(Sessions(spike), Day1, Today, off, Config, consented: true, historyDaysShown: 0);
        Assert.True(projection.FlaggedPlannedDays > 0);
        Assert.Null(PlannerSuggestion.Suggest(Sessions(spike), Day1, Today, off, PlannerTemplates.All, Config));
    }

    [Fact]
    public void A_suggestion_uses_the_edited_templates_and_never_swaps_a_template_for_itself()
    {
        // Staff edited MD-2 to 90 min × RPE 7 = 630 AU, now heavier than MD-4. The suggestion must use those values:
        // applying it has to reproduce exactly the score and peak it reports (review rule 27).
        var edited = PlannerTemplates.All.Select(t => t.Key == "md-2-tactical" ? t with { DurationMin = 90, Rpe = 7 } : t).ToList();
        var md2 = edited.Single(t => t.Key == "md-2-tactical");
        PlannedSessionInput Use(int day, PlannerTemplate template) => new(Day(day), template.Key, template.DurationMin, template.Rpe);
        var plan = Enumerable.Range(36, 7).Select(d => Use(d, md2)).ToList();

        var suggestion = PlannerSuggestion.Suggest(Sessions(Steady300), Day1, Today, plan, edited, Config);

        Assert.NotNull(suggestion);
        Assert.NotEqual(suggestion.FromTemplateKey, suggestion.ToTemplateKey);
        Assert.Equal(630, suggestion.FromLoadAu);
        var to = edited.Single(t => t.Key == suggestion.ToTemplateKey);
        var applied = plan.Select(p => p.Date == suggestion.Date ? new PlannedSessionInput(p.Date, to.Key, to.DurationMin, to.Rpe) : p).ToList();
        var after = LoadProjection.Project(Sessions(Steady300), Day1, Today, applied, Config, consented: true, historyDaysShown: 0);
        Assert.Equal(suggestion.After, PlanScore.Of(after));
        Assert.Equal(suggestion.PeakAcwrAfter, after.PeakAcwrEwma);
    }

    [Fact]
    public void A_suggestion_never_raises_the_peak_or_adds_a_day_below_the_typical_range()
    {
        // An under-loaded player (low chronic after weeks of little load) back for MD-4 and MD-3 on consecutive days:
        // those days go above the typical range while the rest of the week sits below it. Cancelling a session would
        // clear the high days but add low ones: the wrong lesson, so the rule must not offer it.
        int[] quiet = [.. Enumerable.Repeat(300, 21), .. Enumerable.Repeat(60, 14)];
        var t = PlannerTemplates.All.ToDictionary(x => x.Key);
        PlannedSessionInput Use(int day, PlannerTemplate template) => new(Day(day), template.Key, template.DurationMin, template.Rpe);
        List<PlannedSessionInput> plan =
        [
            Use(36, t["md+1-recovery"]), Use(37, t["off"]), Use(38, t["md-4-strength-ssg"]), Use(39, t["md-3-high-intensity"]),
            Use(40, t["md-2-tactical"]), Use(41, t["md-1-activation"]), Use(42, t["off"]),
        ];
        var before = LoadProjection.Project(Sessions(quiet), Day1, Today, plan, Config, consented: true, historyDaysShown: 0);
        var suggestion = PlannerSuggestion.Suggest(Sessions(quiet), Day1, Today, plan, PlannerTemplates.All, Config);

        Assert.True(before.AboveTypicalPlannedDays > 0 && before.BelowTypicalPlannedDays > 0);
        if (suggestion is not null)
        {
            var to = t[suggestion.ToTemplateKey];
            var applied = plan.Select(p => p.Date == suggestion.Date ? Use(p.Date.DayNumber - Day1.DayNumber + 1, to) : p).ToList();
            var after = LoadProjection.Project(Sessions(quiet), Day1, Today, applied, Config, consented: true, historyDaysShown: 0);
            Assert.True(after.PeakAcwrEwma <= before.PeakAcwrEwma);
            Assert.True(after.BelowTypicalPlannedDays <= before.BelowTypicalPlannedDays);
        }
    }

    [Fact]
    public void No_suggestion_for_a_player_with_notes_but_nothing_above_the_typical_range()
    {
        // +20% week on week (a note) but the ratio stays inside 0.8–1.3: nothing to suggest.
        var plan = Enumerable.Range(36, 7).Select(d => Plan(d, 360)).ToList();
        var projection = LoadProjection.Project(Sessions(Steady300), Day1, Today, plan, Config, consented: true, historyDaysShown: 0);
        Assert.True(projection.FlaggedPlannedDays > 0);
        Assert.Equal(0, projection.AboveTypicalPlannedDays);
        Assert.Null(PlannerSuggestion.Suggest(Sessions(Steady300), Day1, Today, plan, PlannerTemplates.All, Config));
    }

    [Fact]
    public void Scores_compare_the_review_marker_first_then_the_typical_range_then_other_flags()
    {
        Assert.True(new PlanScore(0, 5, 7).CompareTo(new PlanScore(1, 0, 0)) < 0);  // one day over 1.5 outweighs anything below it
        Assert.True(new PlanScore(0, 1, 7).CompareTo(new PlanScore(0, 2, 0)) < 0);
        Assert.True(new PlanScore(0, 0, 1).CompareTo(new PlanScore(0, 0, 2)) < 0);
        Assert.True(new PlanScore(0, 0, 0).IsClear);
    }

    [Fact]
    public void Templates_are_heaviest_first_with_load_equal_to_rpe_times_duration()
    {
        Assert.Equal(PlannerTemplates.All.OrderByDescending(t => t.ExpectedLoadAu).Select(t => t.Key), PlannerTemplates.All.Select(t => t.Key));
        Assert.Equal(752, PlannerTemplates.Match.ExpectedLoadAu);   // 94 × 8
        Assert.Equal(210, PlannerTemplates.MatchSub.ExpectedLoadAu); // 30 × 7
        Assert.Equal(0, PlannerTemplates.Off.ExpectedLoadAu);
        Assert.Single(PlannerTemplates.All, t => t.Key == "off");
    }
}
