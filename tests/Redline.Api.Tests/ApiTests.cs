using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>
/// The Coach role is blocked from medical and raw wellness IN THE API, and storylines 1, 3 and 4
/// come out of the real endpoints correctly.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Hop = "HeadOfPerformance";
    private const string Coach = "Coach";
    private const string Physio = "Physio";
    private const string Athlete = "Athlete";

    private async Task<T> Get<T>(string role, string path, int? athleteId = null)
    {
        var response = await api.Client(role, athleteId).GetAsync(path);
        Assert.True(response.IsSuccessStatusCode, $"{role} {path}: {(int)response.StatusCode}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<HttpStatusCode> Status(string? role, string path, int? athleteId = null) =>
        (await api.Client(role, athleteId).GetAsync(path)).StatusCode;

    // ------------------------------------------------------------ Roles are enforced by the server

    [Theory]
    [InlineData("Thabo Mkhize", "wellness")]
    [InlineData("Thabo Mkhize", "hrv")]
    [InlineData("Liam Petersen", "medical")]
    [InlineData("Kayden Moodley", "growth")]
    public async Task Coach_gets_403_for_medical_and_raw_wellness(string athlete, string tab)
    {
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Coach, $"/api/athletes/{api.Id(athlete)}/{tab}"));
        Assert.Equal(HttpStatusCode.OK, await Status(Hop, $"/api/athletes/{api.Id(athlete)}/{tab}"));
        Assert.Equal(HttpStatusCode.OK, await Status(Physio, $"/api/athletes/{api.Id(athlete)}/{tab}"));
    }

    [Fact]
    public async Task Coach_sees_the_composite_status_but_no_wellness_or_hrv_numbers()
    {
        var summary = await Get<AthleteSummaryDto>(Coach, $"/api/athletes/{api.Id("Thabo Mkhize")}/summary");

        Assert.Equal("Flag", summary.ReadinessStatus);
        foreach (var domain in summary.Domains.Where(d => d.Domain is "Wellness" or "Hrv"))
        {
            Assert.Null(domain.Deviation);
            Assert.DoesNotContain("z ", domain.Reason);
            Assert.DoesNotContain("SWC", domain.Reason);
        }
        Assert.DoesNotContain(summary.Reasons, r => r.Contains("wellness z") || r.Contains("SWC"));
        // No index or waterfall for the Coach: penalty ÷ weight, or index minus the visible bars, would reveal the numbers.
        Assert.Null(summary.Index);
        var overview = await Get<SquadOverviewDto>(Coach, "/api/squad/overview");
        Assert.All(overview.Players, p => Assert.Null(p.ReadinessIndex));
        Assert.False(summary.Tabs.Wellness);
        Assert.False(summary.Tabs.Medical);
        Assert.True(summary.Tabs.Load);

        // The same request as Head of Performance shows the evidence.
        var full = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{api.Id("Thabo Mkhize")}/summary");
        Assert.Contains(full.Reasons, r => r.Contains("wellness z"));
    }

    [Fact]
    public async Task Your_line_opens_with_the_area_that_needs_a_look_and_a_coach_gets_no_health_numbers()
    {
        string path = $"/api/athletes/{api.Id("Thabo Mkhize")}/lines";
        var full = await Get<UsualLinesDto>(Hop, path);
        Assert.Equal(["mornings", "heart", "jump", "training"], full.Lines.Select(l => l.Key));
        var first = full.Lines.Single(l => l.Key == full.First);
        Assert.Contains(first.Level, new[] { "Red", "Amber" });
        Assert.Equal("Below", first.Points[^1].Side);
        Assert.All(full.Lines.Where(l => l.Key != "jump"), l => Assert.Equal(28, l.Points.Count));
        Assert.All(full.Lines, l => Assert.Equal((0, 0), (l.Have, l.Need))); // counts only while a baseline is building

        var coach = await Get<UsualLinesDto>(Coach, path);
        foreach (var line in coach.Lines.Where(l => l.Key is "mornings" or "heart"))
        {
            Assert.False(line.Numbers);
            Assert.Empty(line.Points);
            Assert.Equal((0, 0), (line.Have, line.Need));
            Assert.DoesNotMatch(@"\d", line.Text + line.Reason);
        }
        Assert.Contains(coach.Lines, l => l.Key == "training" && l.Points.Count == 28);
        Assert.DoesNotContain(coach.First, new[] { "mornings", "heart" });

        // The same on Today: the reason's line comes with the name, but only for roles that may see it.
        foreach (string role in new[] { Hop, Coach })
        {
            var brief = (await Get<SquadOverviewDto>(role, "/api/squad/overview")).Brief;
            Assert.All(brief.Items.Where(i => i.Section != "needs-a-look"), i => Assert.Null(i.Line));
            Assert.All(brief.Items.Where(i => i.Line is not null), i => Assert.True(i.Line!.Numbers && i.Line.Points.Count > 1));
            var thabo = brief.Items.Single(i => i.AthleteId == api.Id("Thabo Mkhize"));
            Assert.Equal("jump", thabo.Line?.Key); // his strongest reason, and performance data, so a coach may see it too
        }
    }

    [Fact]
    public async Task Athletes_see_only_their_own_data()
    {
        int thabo = api.Id("Thabo Mkhize");
        Assert.Equal(HttpStatusCode.OK, await Status(Athlete, $"/api/athletes/{thabo}/wellness", thabo));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Athlete, $"/api/athletes/{api.Id("Sipho Ndlovu")}/summary", thabo));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Athlete, "/api/squad/overview", thabo));
    }

    [Fact]
    public async Task Reading_medical_data_is_written_to_the_audit_log()
    {
        int liam = api.Id("Liam Petersen");
        await using (var db = api.NewDb())
        {
            int before = await db.AuditLogs.CountAsync(a => a.Entity == "Injury" && a.EntityId == liam.ToString());
            var medical = await Get<MedicalViewDto>(Physio, $"/api/athletes/{liam}/medical");
            Assert.Contains(medical.Injuries, i => i.Type.Contains("Hamstring") && i.Rtp!.Stage == "ReturnToSport");

            int after = await db.AuditLogs.CountAsync(a => a.Entity == "Injury" && a.EntityId == liam.ToString() && a.Role == Physio);
            Assert.True(after > before);
        }
        // A refused request leaves no trace of data access.
        await using (var db = api.NewDb())
        {
            Assert.Equal(HttpStatusCode.Forbidden, await Status(Coach, $"/api/athletes/{liam}/medical"));
            Assert.Equal(0, await db.AuditLogs.CountAsync(a => a.Role == Coach));
        }
    }

    [Fact]
    public async Task A_coach_never_learns_that_an_athlete_declined_consent()
    {
        foreach (string path in new[] { "summary", "load", "cmj" })
        {
            string json = await api.Client(Coach).GetStringAsync($"/api/athletes/{api.Id("Dylan September")}/{path}");
            Assert.DoesNotContain("NotConsented", json);
        }
        string overview = await api.Client(Coach).GetStringAsync("/api/squad/overview");
        Assert.DoesNotContain("NotConsented", overview);

        // Review: "22 of 24 expected", or 91.7 % (only 22/24 gives that in a squad of 25), would tell a coach that
        // someone has wellness consent off. The coach gets no check-in figure.
        var coachKpis = (await Get<SquadOverviewDto>(Coach, "/api/squad/overview")).Kpis;
        Assert.Equal((null, null, null), (coachKpis.CheckInsToday, coachKpis.CheckInsExpected, coachKpis.CheckInCompliancePct));
        var hopKpis = (await Get<SquadOverviewDto>(Hop, "/api/squad/overview")).Kpis;
        Assert.NotNull(hopKpis.CheckInsExpected);
        Assert.NotNull(hopKpis.CheckInCompliancePct);
    }

    [Fact]
    public async Task An_unavailable_player_is_never_read_as_ready()
    {
        // Mandla is injured. His raw readiness status says "not assessed", and he isn't counted as flagged.
        var overview = await Get<SquadOverviewDto>(Hop, "/api/squad/overview");
        var mandla = overview.Players.Single(p => p.FirstName == "Mandla");
        Assert.Equal(("Unavailable", "NotAssessed"), (mandla.DisplayStatus, mandla.ReadinessStatus));
        var summary = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{api.Id("Mandla Mahlangu")}/summary");
        Assert.Equal("NotAssessed", summary.ReadinessStatus);
        Assert.Equal(overview.Players.Count(p => p.Availability != "Unavailable" && p.ReadinessStatus == "Flag"), overview.Kpis.FlaggedCount);
    }

    [Fact]
    public async Task Clinical_notes_are_for_physio_only_and_health_consent_gates_medical_data()
    {
        int liam = api.Id("Liam Petersen");
        var asHop = await Get<MedicalViewDto>(Hop, $"/api/athletes/{liam}/medical");
        var asPhysio = await Get<MedicalViewDto>(Physio, $"/api/athletes/{liam}/medical");
        Assert.All(asHop.Injuries, i => Assert.Null(i.Notes));              // s32: duty of confidentiality
        Assert.Contains(asPhysio.Injuries, i => i.Notes is not null);

        // Karabo withdraws health & medical consent today: his injury history is no longer shown to anyone.
        int karabo = api.Id("Karabo Letsoalo");
        Assert.NotEmpty((await Get<MedicalViewDto>(Physio, $"/api/athletes/{karabo}/medical")).Injuries);
        await using (var db = api.NewDb())
        {
            var asOf = (await db.SeedRuns.SingleAsync()).AsOfDate;
            db.ConsentRecords.Add(new Redline.Domain.ConsentRecord
            {
                AthleteId = karabo,
                ConsentType = Redline.Domain.ConsentType.HealthMedical,
                Granted = false,
                Version = "2026.1",
                TimestampUtc = asOf.ToDateTime(new TimeOnly(8, 0), DateTimeKind.Utc),
                GivenBy = Redline.Domain.ConsentGivenBy.Self,
            });
            await db.SaveChangesAsync();
        }
        api.InvalidateCache();
        var withdrawn = await Get<MedicalViewDto>(Physio, $"/api/athletes/{karabo}/medical");
        Assert.Equal("NotConsented", withdrawn.Availability);
        Assert.Empty(withdrawn.Injuries);
    }

    [Fact]
    public async Task Consent_outranks_role_no_wellness_for_an_athlete_who_declined()
    {
        var wellness = await Get<WellnessViewDto>(Hop, $"/api/athletes/{api.Id("Dylan September")}/wellness");
        Assert.Equal("NotConsented", wellness.Availability);
        Assert.Empty(wellness.Days);

        var summary = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{api.Id("Dylan September")}/summary");
        Assert.Equal("InsufficientData", summary.ReadinessStatus);
        Assert.Equal("Readiness status not available", summary.Reasons[0]); // neutral: never hints at the consent choice
    }

    // ------------------------------------------------------------ Storylines 1, 3, 4 through the API

    [Fact]
    public async Task Storyline_1_Sipho_is_flagged_with_a_load_spike_named_in_todays_brief()
    {
        var overview = await Get<SquadOverviewDto>(Hop, "/api/squad/overview");
        var sipho = overview.Players.Single(p => p.LastName == "Ndlovu");
        Assert.Equal("Flag", sipho.DisplayStatus);
        Assert.Contains("RapidIncrease", sipho.LoadFlags);
        Assert.Contains(overview.Brief.Items, i => i.Name == "Sipho Ndlovu" && i.Section == "needs-a-look" && i.Text.Contains("chronic (EWMA)"));

        var load = await Get<LoadViewDto>(Coach, $"/api/athletes/{sipho.Id}/load");
        Assert.Equal("RapidIncrease", load.Ewma.Band);
        Assert.InRange(load.Ewma.Ratio!.Value, 1.5, 2.2);
        Assert.Null(load.Uncoupled.Band); // no band on the uncoupled view
        Assert.Equal(56, load.Days.Count);
    }

    [Fact]
    public async Task Storyline_3_Thabo_is_flagged_on_wellness_and_hrv_with_normal_load()
    {
        var overview = await Get<SquadOverviewDto>(Hop, "/api/squad/overview");
        var thabo = overview.Players.Single(p => p.LastName == "Mkhize");
        Assert.Equal("Flag", thabo.DisplayStatus);
        Assert.Empty(thabo.LoadFlags);
        Assert.Contains(overview.Brief.Items, i => i.Name == "Thabo Mkhize" && i.Text.Contains("load in the typical range"));

        var hrv = await Get<HrvViewDto>(Hop, $"/api/athletes/{thabo.Id}/hrv");
        Assert.Equal("Below", hrv.Days[^1].Position);
        var wellness = await Get<WellnessViewDto>(Hop, $"/api/athletes/{thabo.Id}/wellness");
        Assert.True(wellness.Days[^1].WellnessZ < -1);
        Assert.Contains(wellness.Days[^1].Items, i => i.Item == "Sleep" && i.Raw is not null); // raw answers next to z
    }

    [Fact]
    public async Task Storyline_4_Kayden_is_building_baselines_with_designed_empty_states()
    {
        int kayden = api.Id("Kayden Moodley");
        var summary = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{kayden}/summary");
        Assert.Equal("InsufficientData", summary.ReadinessStatus);
        Assert.Null(summary.Index);
        Assert.True(summary.Athlete.IsMinor);
        Assert.True(summary.Tabs.Growth);

        var load = await Get<LoadViewDto>(Hop, $"/api/athletes/{kayden}/load");
        Assert.Equal("BuildingBaseline", load.Ewma.Availability);
        Assert.Equal(15, load.Ewma.UnlocksInDays); // "Acute vs chronic load unlocks in 15 days"

        var wellness = await Get<WellnessViewDto>(Hop, $"/api/athletes/{kayden}/wellness");
        Assert.Equal("BuildingBaseline", wellness.Availability);
        Assert.Equal(14, wellness.EntriesNeeded);

        var growth = await Get<GrowthViewDto>(Hop, $"/api/athletes/{kayden}/growth");
        Assert.Equal("Available", growth.Availability);
        Assert.False(growth.IsRapid);
    }

    [Fact]
    public async Task Injured_players_read_unavailable_not_ready_and_waterfalls_sum_exactly()
    {
        var overview = await Get<SquadOverviewDto>(Hop, "/api/squad/overview");
        var mandla = overview.Players.Single(p => p.LastName == "Mahlangu");
        Assert.Equal("Unavailable", mandla.DisplayStatus);
        Assert.Null(mandla.ReadinessIndex); // availability outranks readiness: no "100" next to "Unavailable"
        var mandlaSummary = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{mandla.Id}/summary");
        Assert.Null(mandlaSummary.Index);
        Assert.NotNull(mandlaSummary.AvailabilityNote);
        Assert.Equal(25, overview.Players.Count);
        Assert.Equal(7, overview.Microcycle.Count);
        Assert.Equal(3, overview.Kpis.DaysToNextMatch);

        foreach (var player in overview.Players.Where(p => p.ReadinessIndex is not null))
        {
            var summary = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{player.Id}/summary");
            Assert.Equal(summary.Index!.Index, summary.Index.Start - summary.Index.Steps.Sum(s => s.Penalty));
        }
    }

    [Fact]
    public async Task Liam_in_return_to_sport_is_worded_honestly_per_role()
    {
        var hop = await Get<SquadOverviewDto>(Hop, "/api/squad/overview");
        Assert.Contains(hop.Brief.Items, i => i.Name == "Liam Petersen" && i.Text.Contains("full training, not yet match-fit"));
        var coach = await Get<SquadOverviewDto>(Coach, "/api/squad/overview");
        var liam = coach.Brief.Items.Single(i => i.Name == "Liam Petersen" && i.Section == "availability");
        Assert.DoesNotContain("return to sport", liam.Text);                // no clinical stage for the Coach
        Assert.Contains("limited availability", liam.Text);
    }

    [Fact]
    public async Task Every_waterfall_bar_points_to_an_explain_entry()
    {
        var metrics = await Get<List<MetricInfoDto>>(Coach, "/api/metrics");
        var summary = await Get<AthleteSummaryDto>(Hop, $"/api/athletes/{api.Id("Sipho Ndlovu")}/summary");
        Assert.All(summary.Index!.Steps, s => Assert.Contains(metrics, m => m.Key == s.MetricKey));
        Assert.All(metrics, m => Assert.False(string.IsNullOrWhiteSpace(m.WhatItDoesNotMean)));
    }
}
