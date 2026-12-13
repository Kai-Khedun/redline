using System.Net;
using System.Net.Http.Json;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>The What-If planner API on the seeded demo season.</summary>
public sealed class PlannerApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Coach = "Coach";

    private async Task<PlannerSetupDto> Setup() => (await api.Client(Coach).GetFromJsonAsync<PlannerSetupDto>("/api/planner"))!;

    private static PlannerRequestDto DefaultPlan(PlannerSetupDto setup, IReadOnlyList<PlannerOverrideDto>? overrides = null)
    {
        var templates = setup.Templates.ToDictionary(t => t.Key);
        return new PlannerRequestDto(
            [.. setup.Days.Select(d => new PlannedSessionDto(d.Date, d.DefaultTemplateKey, templates[d.DefaultTemplateKey].DurationMin, templates[d.DefaultTemplateKey].Rpe))],
            overrides);
    }

    private async Task<PlannerResponseDto> Project(string role, PlannerRequestDto request)
    {
        var response = await api.Client(role).PostAsJsonAsync("/api/planner/project", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlannerResponseDto>())!;
    }

    [Fact]
    public async Task Setup_has_the_next_7_days_with_saturdays_match_and_is_staff_only()
    {
        var setup = await Setup();
        Assert.Equal(7, setup.Days.Count);
        Assert.Equal(setup.Today.AddDays(1), setup.Days[0].Date);
        Assert.Contains(setup.Days, d => d.DefaultTemplateKey == "match" && d.Date.DayOfWeek == DayOfWeek.Saturday);
        // Match templates come from this season's own appearances, not the 94-minute maximum.
        var match = Assert.Single(setup.Templates, t => t.Key == "match");
        Assert.InRange(match.ExpectedLoadAu, 600, 752);
        Assert.StartsWith("This season's 45+ minute appearances", match.Source);
        var sub = Assert.Single(setup.Templates, t => t.Key == "match-sub");
        Assert.InRange(sub.ExpectedLoadAu, 120, 210);
        Assert.Equal(70, setup.Templates.Single(t => t.Key == "md-3-high-intensity").HsrSharePct);
        Assert.Equal(1.5, setup.Bands.ReviewThreshold);
        Assert.Contains("never changes a match", setup.SuggestionRule);

        var athlete = api.Client("Athlete", api.Id("Sipho Ndlovu"));
        Assert.Equal(HttpStatusCode.Forbidden, (await athlete.GetAsync("/api/planner")).StatusCode);
    }

    [Fact]
    public async Task Today_in_the_projection_is_the_same_number_as_player_360()
    {
        // Same code path: the projection's "today" equals the Load tab's EWMA ratio for every athlete with one.
        var projection = await Project(Coach, DefaultPlan(await Setup()));
        foreach (var athlete in projection.Athletes.Where(a => a.TodayAcwrEwma is not null))
        {
            var load = await api.Client(Coach).GetFromJsonAsync<LoadViewDto>($"/api/athletes/{athlete.AthleteId}/load");
            Assert.Equal(load!.Ewma.Ratio, athlete.TodayAcwrEwma);
        }
        var sipho = projection.Athletes.Single(a => a.Name == "Sipho Ndlovu");
        Assert.Equal(1.59, sipho.TodayAcwrEwma);
        Assert.Equal(28, sipho.Days.Count);                       // 21 days of history + 7 planned
        Assert.Equal(7, sipho.Days.Count(d => d.IsPlanned));
    }

    [Fact]
    public async Task Unavailable_building_and_declined_athletes_are_handled_honestly()
    {
        string json = await (await api.Client(Coach).PostAsJsonAsync("/api/planner/project", DefaultPlan(await Setup()))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("NotConsented", json);              // rule 17: the Coach never learns who declined
        var projection = System.Text.Json.JsonSerializer.Deserialize<PlannerResponseDto>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        var mandla = projection.Athletes.Single(a => a.Name == "Mandla Mahlangu");
        Assert.Equal("Unavailable", mandla.Availability);         // planned by the medical team, not projected
        Assert.Empty(mandla.Days);

        var kayden = projection.Athletes.Single(a => a.Name == "Kayden Moodley");
        Assert.Equal(8, kayden.ChronicUnlocksInDays);             // 13 days today + 7 planned = 20 of 28
        Assert.Null(kayden.PeakAcwrEwma);
    }

    [Fact]
    public async Task A_heavier_week_for_sipho_is_flagged_and_gets_a_suggestion_that_never_touches_the_match()
    {
        var setup = await Setup();
        var templates = setup.Templates.ToDictionary(t => t.Key);
        int sipho = api.Id("Sipho Ndlovu");
        // Swap Thursday's recovery and Friday's activation for the two heaviest training sessions.
        var md3 = templates["md-3-high-intensity"];
        var md4 = templates["md-4-strength-ssg"];
        PlannerOverrideDto[] overrides =
        [
            new(sipho, setup.Days[0].Date, md3.Key, md3.DurationMin, md3.Rpe),
            new(sipho, setup.Days[1].Date, md4.Key, md4.DurationMin, md4.Rpe),
        ];
        var projection = await Project(Coach, DefaultPlan(setup, overrides));
        var result = projection.Athletes.Single(a => a.AthleteId == sipho);

        Assert.True(result.RapidIncreaseDays > 0);
        Assert.Contains(result.Flags, f => f.Kind == "RapidIncrease");
        var suggestion = Assert.IsType<PlanSuggestionDto>(result.Suggestion);
        Assert.NotEqual("match", suggestion.FromTemplateKey);
        Assert.False(templates[suggestion.ToTemplateKey].IsMatch);
        Assert.True(suggestion.RapidIncreaseDaysAfter < suggestion.RapidIncreaseDaysBefore);
        Assert.StartsWith("Swap ", suggestion.Text);
        Assert.Equal(sipho, projection.Athletes[0].AthleteId);    // the most flagged athlete is listed first
    }

    [Fact]
    public async Task The_default_plan_highlights_only_players_who_leave_the_typical_range()
    {
        // The per-player match-day defaults keep the club's plan realistic, so few players leave the band.
        var setup = await Setup();
        Assert.NotEmpty(setup.DefaultOverrides);
        Assert.All(setup.DefaultOverrides, o => Assert.Contains(o.TemplateKey, new[] { "match-sub", "off", "md+1-top-up" }));
        var overrides = setup.DefaultOverrides.ToList();
        var projection = await Project(Coach, DefaultPlan(setup, overrides));
        var highlighted = projection.Athletes.Where(a => a.AboveTypicalDays > 0).ToList();
        Assert.InRange(highlighted.Count, 1, 6);
        Assert.Contains(highlighted, a => a.Name == "Sipho Ndlovu");
    }

    [Fact]
    public async Task Suggestions_use_edited_templates_and_apply_exactly_as_described()
    {
        // Staff edit MD-4 to 120′ × RPE 8 (960 AU) and give Sipho two of them. The suggestion must be built from those
        // values: applying it reproduces the "after" numbers it reports.
        var setup = await Setup();
        int sipho = api.Id("Sipho Ndlovu");
        TemplateEditDto[] edits = [new("md-4-strength-ssg", 120, 8)];
        PlannerOverrideDto[] heavy =
        [
            new(sipho, setup.Days[0].Date, "md-4-strength-ssg", 120, 8),
            new(sipho, setup.Days[1].Date, "md-4-strength-ssg", 120, 8),
        ];
        var request = DefaultPlan(setup, [.. setup.DefaultOverrides.Where(o => o.AthleteId != sipho), .. heavy]) with { Templates = edits };
        var result = (await Project(Coach, request)).Athletes.Single(a => a.AthleteId == sipho);
        var suggestion = Assert.IsType<PlanSuggestionDto>(result.Suggestion);
        Assert.NotEqual(suggestion.FromTemplateKey, suggestion.ToTemplateKey);
        Assert.Equal(960, suggestion.FromLoadAu);

        var templates = setup.Templates.ToDictionary(t => t.Key);
        var to = templates[suggestion.ToTemplateKey];
        var applied = heavy.Select(o => o.Date == suggestion.Date ? o with { TemplateKey = to.Key, DurationMin = to.DurationMin, Rpe = to.Rpe } : o).ToList();
        var after = (await Project(Coach, DefaultPlan(setup, [.. setup.DefaultOverrides.Where(o => o.AthleteId != sipho), .. applied]) with { Templates = edits }))
            .Athletes.Single(a => a.AthleteId == sipho);
        Assert.Equal(suggestion.AboveTypicalDaysAfter, after.AboveTypicalDays);
        Assert.Equal(suggestion.RapidIncreaseDaysAfter, after.RapidIncreaseDays);
        Assert.Equal(suggestion.PeakAcwrAfter, after.PeakAcwrEwma);
    }

    [Fact]
    public async Task Only_highlighted_players_get_a_suggestion_and_never_one_that_raises_the_peak()
    {
        var setup = await Setup();
        var projection = await Project(Coach, DefaultPlan(setup, setup.DefaultOverrides.ToList()));
        Assert.All(projection.Athletes.Where(a => a.Suggestion is not null), a =>
        {
            Assert.True(a.AboveTypicalDays > 0);
            Assert.True(a.Suggestion!.PeakAcwrAfter <= a.Suggestion.PeakAcwrBefore);
        });
        Assert.All(projection.Athletes.Where(a => a.AboveTypicalDays > 0 && a.Suggestion is null), a => Assert.NotNull(a.NoSuggestion));
        Assert.All(projection.Athletes.Where(a => a.AboveTypicalDays == 0), a => Assert.Null(a.Suggestion));
        var mandla = projection.Athletes.Single(a => a.Name == "Mandla Mahlangu");
        Assert.Null(mandla.ChronicUnlocksInDays);                 // not projected: no made-up countdown
        Assert.Equal("Modified", projection.Athletes.Single(a => a.Name == "Liam Petersen").Availability);
        Assert.All(projection.Athletes.Where(a => a.Days.Count > 0 && a.Name != "Kayden Moodley"), a => Assert.NotNull(a.HsrPer90M));
    }

    [Fact]
    public async Task A_match_that_causes_the_high_day_is_named_instead_of_blaming_the_past()
    {
        // Sipho with a full match on Saturday: if the match day is above the typical range and no training swap helps,
        // the reason names the match (selection is the coach's call), not "the last few weeks".
        var setup = await Setup();
        var projection = await Project(Coach, DefaultPlan(setup, setup.DefaultOverrides.ToList()));
        foreach (var athlete in projection.Athletes.Where(a => a.NoSuggestion is not null))
        {
            var matchAbove = athlete.Days.Any(d => d.IsPlanned && d.TemplateKey is "match" or "match-sub" && d.Band is "AboveTypical" or "RapidIncrease");
            Assert.Equal(matchAbove, athlete.NoSuggestion!.StartsWith("A day above the typical range is the match", StringComparison.Ordinal));
            Assert.DoesNotContain("fades on its own", athlete.NoSuggestion);
        }
    }

    [Fact]
    public async Task Without_performance_consent_the_coach_sees_not_available_and_hop_sees_not_consented()
    {
        // No seeded athlete has declined GPS & performance consent, so withdraw one here.
        int ruan = api.Id("Ruan Steyn");
        await using (var db = api.NewDb())
        {
            db.ConsentRecords.Add(new Redline.Domain.ConsentRecord
            {
                AthleteId = ruan, ConsentType = Redline.Domain.ConsentType.GpsPerformance, Granted = false, Version = "2026.1",
                TimestampUtc = DateTime.UtcNow, GivenBy = Redline.Domain.ConsentGivenBy.Self,
            });
            await db.SaveChangesAsync();
        }
        api.InvalidateCache();
        var setup = await Setup();
        var coach = (await Project(Coach, DefaultPlan(setup))).Athletes.Single(a => a.AthleteId == ruan);
        var hop = (await Project("HeadOfPerformance", DefaultPlan(setup))).Athletes.Single(a => a.AthleteId == ruan);
        Assert.Equal("NotAvailable", coach.Availability);
        Assert.Equal("NotConsented", hop.Availability);
        Assert.Empty(coach.Days);
    }

    [Fact]
    public async Task Invalid_plans_are_rejected()
    {
        var setup = await Setup();
        var plan = DefaultPlan(setup);
        var outside = plan with { SquadPlan = [.. plan.SquadPlan, new PlannedSessionDto(setup.Today, "md-2-tactical", 65, 4)] };
        var badRpe = plan with { SquadPlan = [new PlannedSessionDto(setup.Days[0].Date, "md-2-tactical", 65, 11)] };
        var unknown = plan with { Overrides = [new PlannerOverrideDto(999_999, setup.Days[0].Date, "off", 0, 0)] };
        var badTemplate = plan with { Templates = [new TemplateEditDto("md-4-strength-ssg", 0, 5)] };
        foreach (var bad in new[] { outside, badRpe, unknown, badTemplate })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Coach).PostAsJsonAsync("/api/planner/project", bad)).StatusCode);
        }
    }
}
