using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Domain;

namespace Redline.Api.Tests;

/// <summary>
/// The return-to-play board (brief §4.7): medical staff and the head of performance only; live criteria against the
/// player's own pre-injury values; "return to performance" only after both sign-offs.
/// </summary>
public sealed class RtpApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Hop = "HeadOfPerformance";
    private const string Physio = "Physio";

    private async Task<RtpBoardDto> Board(string role) => (await api.Client(role).GetFromJsonAsync<RtpBoardDto>("/api/rtp"))!;

    private static RtpCardDto CaseOf(RtpBoardDto board, string name) => board.Cases.Single(c => c.Name == name);

    [Fact]
    public async Task The_board_is_for_medical_staff_and_the_head_of_performance_with_live_values_against_own_baselines()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").GetAsync("/api/rtp")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Athlete", api.Id("Liam Petersen")).GetAsync("/api/rtp")).StatusCode);

        var board = await Board(Physio);
        Assert.Equal(5, board.Stages.Count);
        Assert.Contains("never move a player on by themselves", board.CriteriaNote);
        Assert.Contains(board.Cases, c => c.Name == "Mandla Mahlangu");
        Assert.Contains(board.Cases, c => c.Name == "Kagiso Molefe" && c.Closed);          // returned 46 days ago: still shown
        Assert.DoesNotContain(board.Cases, c => c.Name == "Karabo Letsoalo");               // returned in August: dropped off

        // Liam: best peak since the injury in the last 14 days 8.57 m/s ÷ baseline MSS 9.25 m/s = 92.6 % → 93 %, target 90 %.
        var liam = CaseOf(board, "Liam Petersen");
        var speed = liam.Criteria.Single(c => c.Metric == "MaxSpeedPctOfBaselineMss");
        Assert.Equal((93.0, 9.25, true), (speed.ValuePct!.Value, speed.Reference!.Value, speed.Met!.Value));
        Assert.Equal("Max speed ≥ 90% of baseline MSS", speed.Label);
        Assert.Equal(4, liam.Criteria.Count);
        Assert.NotEmpty(liam.ChronicCurve);
        Assert.NotNull(liam.PreInjuryChronicAu);

        // Clinical notes: medical staff only.
        Assert.NotNull(liam.Injury!.Notes);
        Assert.Null(CaseOf(await Board(Hop), "Liam Petersen").Injury!.Notes);

        // Review: every athlete whose medical detail was on screen has their own audit row (who viewed my data?).
        await using var db = api.NewDb();
        foreach (var name in new[] { "Liam Petersen", "Mandla Mahlangu", "Kagiso Molefe" })
        {
            string id = api.Id(name).ToString();
            Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == id && a.Entity == "RtpCase+Notes" && a.Role == "Physio"), name);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == id && a.Entity == "RtpCase" && a.Role == "HeadOfPerformance"), name);
        }
    }

    [Fact]
    public async Task The_medical_team_moves_cases_but_never_straight_to_return_to_performance()
    {
        int mandlaCase = CaseOf(await Board(Physio), "Mandla Mahlangu").CaseId;
        var move = (string stage) => new RtpStageChangeDto(stage);

        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client(Hop).PatchAsJsonAsync($"/api/rtp/{mandlaCase}/stage", move("ReturnToParticipation"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client(Physio).PatchAsJsonAsync($"/api/rtp/{mandlaCase}/stage", move("ReturnToPerformance"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Physio).PatchAsJsonAsync($"/api/rtp/{mandlaCase}/stage", move("Healed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client(Physio).PostAsJsonAsync($"/api/rtp/{mandlaCase}/sign-off", new RtpSignOffRequestDto("Ready", null))).StatusCode); // not in return to sport

        var response = await api.Client(Physio).PatchAsJsonAsync($"/api/rtp/{mandlaCase}/stage", move("ReturnToParticipation"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var mandla = CaseOf((await response.Content.ReadFromJsonAsync<RtpBoardDto>())!, "Mandla Mahlangu");
        Assert.Equal(("ReturnToParticipation", 0), (mandla.Stage, mandla.DaysInStage));
        await using (var db = api.NewDb())
        {
            Assert.Equal(AvailabilityStatus.Modified, (await db.Athletes.SingleAsync(a => a.Id == api.Id("Mandla Mahlangu"))).Status);
        }

        // Targets are staff-set, within 50–120 % of the player's own reference.
        int criterion = mandla.Criteria.Single(c => c.Metric == "MaxSpeedPctOfBaselineMss").Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Physio).PutAsJsonAsync($"/api/rtp/{mandlaCase}/criteria/{criterion}", new RtpTargetDto(200))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client(Hop).PutAsJsonAsync($"/api/rtp/{mandlaCase}/criteria/{criterion}", new RtpTargetDto(85))).StatusCode);
        var edited = (await (await api.Client(Physio).PutAsJsonAsync($"/api/rtp/{mandlaCase}/criteria/{criterion}", new RtpTargetDto(85))).Content.ReadFromJsonAsync<RtpBoardDto>())!;
        Assert.Equal("Max speed ≥ 85% of baseline MSS", CaseOf(edited, "Mandla Mahlangu").Criteria.Single(c => c.Id == criterion).Label);
    }

    [Fact]
    public async Task Return_to_performance_needs_the_physio_and_the_head_of_performance()
    {
        int liamCase = CaseOf(await Board(Physio), "Liam Petersen").CaseId;

        string url = $"/api/rtp/{liamCase}/sign-off";

        // The player is part of the decision: without his view there is no sign-off.
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).PostAsJsonAsync(url, new RtpSignOffRequestDto("Maybe", null))).StatusCode);
        // A player who doesn't feel ready isn't overruled, whatever the reason given.
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client(Hop).PostAsJsonAsync(url, new RtpSignOffRequestDto("NotReady", "All criteria reviewed, he will be fine."))).StatusCode);
        // Liam's CMJ (91 %) and chronic load (66 %) are below target: signing anyway needs a written reason.
        var noReason = await api.Client(Hop).PostAsJsonAsync(url, new RtpSignOffRequestDto("Ready", "ok"));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Contains("CMJ", (await noReason.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Detail);

        const string reason = "Jump within his noise band; load rebuilt over 3 full weeks, agreed with Liam.";
        var afterHop = CaseOf((await (await api.Client(Hop).PostAsJsonAsync(url, new RtpSignOffRequestDto("Ready", reason))).Content.ReadFromJsonAsync<RtpBoardDto>())!, "Liam Petersen");
        Assert.Equal("ReturnToSport", afterHop.Stage);                  // one sign-off is not enough
        Assert.NotNull(afterHop.SignOff.PerformanceUtc);
        Assert.Null(afterHop.SignOff.PhysioUtc);
        Assert.Equal((reason, "Ready"), (afterHop.SignOff.PerformanceNote, afterHop.SignOff.PerformancePlayerView));

        // Each signer records what the player told them: the physio's "not sure" doesn't overwrite the earlier "ready".
        var afterBoth = CaseOf((await (await api.Client(Physio).PostAsJsonAsync(url, new RtpSignOffRequestDto("NotSure", "Unsure about sprinting; agreed a graded first match."))).Content.ReadFromJsonAsync<RtpBoardDto>())!, "Liam Petersen");
        Assert.Equal("ReturnToPerformance", afterBoth.Stage);
        Assert.Equal(("NotSure", "Ready"), (afterBoth.SignOff.PhysioPlayerView, afterBoth.SignOff.PerformancePlayerView));
        Assert.True(afterBoth.Closed);
        await using (var db = api.NewDb())
        {
            var liam = await db.Athletes.SingleAsync(a => a.Id == api.Id("Liam Petersen"));
            Assert.Equal(AvailabilityStatus.Available, liam.Status);
            Assert.Equal(2, await db.AuditLogs.CountAsync(a => a.Entity == "RtpSignOff" && a.EntityId == liam.Id.ToString()));
        }

        // A closed case can't be moved; a new injury would open a new case.
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client(Physio).PatchAsJsonAsync($"/api/rtp/{liamCase}/stage", new RtpStageChangeDto("RehabControl"))).StatusCode);
    }
}
