using Redline.Api.Live;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>Bring your own run, and live phones on the big screen: the numbers, and the promises about location.</summary>
[Trait("Category", "Integration")]
public sealed class RunsAndLiveApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const double Lat = -29.8285, Lon = 31.0304;
    // One second at 3 m/s due north: 3 m ÷ (6 371 008.8 m × π/180) = 0.0000269797°.
    private const double StepDeg = 3 / 111195.0797;

    private static string Text(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static string Gpx(int seconds)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\"?><gpx xmlns=\"http://www.topografix.com/GPX/1/1\"><trk><trkseg>");
        for (int t = 0; t <= seconds; t++)
        {
            xml.Append($"<trkpt lat=\"{Text(Lat + t * StepDeg)}\" lon=\"{Text(Lon)}\"><time>{new DateTime(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc).AddSeconds(t):yyyy-MM-ddTHH:mm:ssZ}</time></trkpt>");
        }
        return xml.Append("</trkseg></trk></gpx>").ToString();
    }

    private async Task<RunDto> Preview(string file, string content)
    {
        var response = await api.Anonymous().PostAsJsonAsync("/api/runs/preview", new RunUploadDto(file, content, null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RunDto>())!;
    }

    [Fact]
    public async Task A_gpx_a_tcx_and_a_vest_csv_give_the_same_run()
    {
        // 120 s at 3 m/s = 360 m, 10.8 km/h.
        var gpx = await Preview("Morning.gpx", Gpx(120));
        Assert.Equal(("Morning", "Gpx", new DateOnly(2026, 12, 20), 360d, 10.8), (gpx.Name, gpx.Source, gpx.RecordedOn, gpx.DistanceM, gpx.FastestKmh));
        Assert.False(gpx.SprintsReliable);
        Assert.Null(gpx.Sprints); // a phone or watch never gets sprint numbers
        Assert.Contains("too slowly to measure single sprints", gpx.Note);

        string tcx = "<TrainingCenterDatabase xmlns=\"http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2\"><Activities>" + string.Concat(Enumerable.Range(0, 121).Select(t =>
            $"<Trackpoint><Time>2026-12-20T06:{t / 60:00}:{t % 60:00}Z</Time><Position><LatitudeDegrees>{Text(Lat + t * StepDeg)}</LatitudeDegrees><LongitudeDegrees>{Text(Lon)}</LongitudeDegrees></Position></Trackpoint>")) + "</Activities></TrainingCenterDatabase>";
        Assert.Equal(360, (await Preview("activity.tcx", tcx)).DistanceM);

        // A vest at 10 Hz, with lines about the session above the header. 20 s at 8 m/s (28.8 km/h) is one sprint.
        string csv = "Athlete;Somebody\nSession;Training\nSeconds;Velocity;Latitude;Longitude\n" + string.Join('\n', Enumerable.Range(0, 201).Select(i => $"{Text(i / 10.0)};8;{Text(Lat + i * StepDeg * 8 / 30)};{Text(Lon)}"));
        var vest = await Preview("vest.csv", csv);
        Assert.True(vest.SprintsReliable);
        Assert.Equal((160d, 28.8, 1), (vest.DistanceM, vest.FastestKmh, vest.Sprints));
        Assert.Contains("10 times a second", vest.Note);

        // A real sprint is short: 30 s at 3 m/s, 3 s at 8 m/s, 30 s at 3 m/s = 204 m and one sprint.
        double North(double t) => t <= 30 ? 3 * t : t <= 33 ? 90 + 8 * (t - 30) : 114 + 3 * (t - 33);
        string jog = "Seconds,Latitude,Longitude\n" + string.Join('\n', Enumerable.Range(0, 631).Select(i => $"{Text(i / 10.0)},{Text(Lat + North(i / 10.0) * StepDeg / 3)},{Text(Lon)}"));
        var sprint = await Preview("sprint.csv", jog);
        Assert.Equal((204d, 1), (sprint.DistanceM, sprint.Sprints));
    }

    [Fact]
    public async Task A_run_never_says_where_on_earth_it_was()
    {
        string raw = await (await api.Anonymous().PostAsJsonAsync("/api/runs/preview", new RunUploadDto("run.gpx", Gpx(60), null))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("29.8", raw);
        Assert.DoesNotContain("31.03", raw);
        Assert.DoesNotContain("latitude", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("run.fit", "binary", "Export GPX")]
    [InlineData("route.gpx", "<gpx><trk><trkseg><trkpt lat=\"1\" lon=\"1\"/><trkpt lat=\"1\" lon=\"2\"/></trkseg></trk></gpx>", "no times")]
    [InlineData("notes.csv", "a,b\n1,2", "couldn't find positions")]
    [InlineData("evil.gpx", "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><gpx>&e;</gpx>", "damaged")]
    public async Task Files_that_cannot_work_say_why(string name, string content, string expected)
    {
        var response = await api.Anonymous().PostAsJsonAsync("/api/runs/preview", new RunUploadDto(name, content, null));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expected, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }

    [Fact]
    public async Task A_saved_run_belongs_to_one_athlete_and_is_stored_without_its_location()
    {
        int sipho = api.Id("Sipho Ndlovu");
        var mine = api.Client("Athlete", sipho);
        var saved = (await (await mine.PostAsJsonAsync("/api/me/runs", new RunUploadDto("run.gpx", Gpx(60), "Beach run"))).Content.ReadFromJsonAsync<RunDto>())!;
        Assert.Equal("Beach run", Assert.Single((await mine.GetFromJsonAsync<List<RunSummaryDto>>("/api/me/runs"))!).Name);
        Assert.Equal(180, (await mine.GetFromJsonAsync<RunDto>($"/api/me/runs/{saved.Id}"))!.DistanceM);
        await using (var db = api.NewDb())
        {
            string stored = (await db.RecordedRuns.SingleAsync(r => r.AthleteId == sipho)).ResultJson;
            Assert.DoesNotContain("29.8", stored);
            Assert.DoesNotContain("31.03", stored);
        }

        // Not another player, not staff, not without signing in, and not without performance consent (Karabo switches it off).
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client("Athlete", api.Id("Thabo Mkhize")).GetAsync($"/api/me/runs/{saved.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("HeadOfPerformance").GetAsync("/api/me/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/me/runs")).StatusCode);
        var karabo = api.Client("Athlete", api.Id("Karabo Letsoalo"));
        var off = Enum.GetNames<Domain.ConsentType>().ToDictionary(t => t, _ => false);
        await karabo.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(off, null));
        Assert.Equal(HttpStatusCode.Conflict, (await karabo.PostAsJsonAsync("/api/me/runs", new RunUploadDto("run.gpx", Gpx(60), null))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await mine.DeleteAsync($"/api/me/runs/{saved.Id}")).StatusCode);
        Assert.Empty((await mine.GetFromJsonAsync<List<RunSummaryDto>>("/api/me/runs"))!);
    }

    [Fact]
    public async Task A_phone_joins_with_a_code_and_the_screen_gets_metres_not_a_location()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Athlete", api.Id("Sipho Ndlovu")).PostAsync("/api/live", null)).StatusCode);
        var staff = api.Client("Coach");
        var session = (await (await staff.PostAsync("/api/live", null)).Content.ReadFromJsonAsync<LiveSessionDto>())!;
        Assert.Equal(6, session.Code.Length);
        Assert.Equal(HttpStatusCode.OK, (await api.Anonymous().GetAsync($"/api/live/{session.Code.ToLowerInvariant()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Anonymous().GetAsync("/api/live/WRONG1")).StatusCode);

        await using var screen = api.Hub("/hubs/live", "Coach");
        var seen = new List<string>();
        var left = new TaskCompletionSource<int>();
        var ended = new TaskCompletionSource();
        screen.On<System.Text.Json.JsonElement>("runner", r => { lock (seen) { seen.Add(r.GetRawText()); } });
        screen.On<int>("left", id => left.TrySetResult(id));
        screen.On("ended", () => ended.TrySetResult());
        await screen.StartAsync();
        Assert.Empty(await screen.InvokeAsync<List<LiveRunnerDto>>("Watch", session.Code));

        await using var phone = api.Hub("/hubs/live", null); // no sign-in
        await phone.StartAsync();
        await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync<List<LiveRunnerDto>>("Watch", session.Code));
        await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync<LiveJoinedDto>("Join", "WRONG1", "Kai", false, "Adult"));
        await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync<LiveJoinedDto>("Join", session.Code, "Kai", false, "Nobody")); // nobody said yes
        var me = (await phone.InvokeAsync<LiveJoinedDto>("Join", session.Code, "  Kai <b>", false, "Adult")).Runner;
        Assert.Equal("Kai b", me.Name);

        LiveRunnerDto? last = null;
        for (int t = 0; t <= 20; t++)
        {
            last = await phone.InvokeAsync<LiveRunnerDto?>("Move", Lat + t * StepDeg, Lon, 5.0, t * 1000.0);
        }
        Assert.Equal((0d, 60d, 60d, 10.8), (last!.X, last.Y, last.DistanceM, last.Kmh)); // 20 s at 3 m/s
        Assert.Null(await phone.InvokeAsync<LiveRunnerDto?>("Move", Lat, Lon, 90.0, 21000.0)); // ±90 m is no use

        // Someone in another city still lands on the pitch.
        await using var far = api.Hub("/hubs/live", null);
        await far.StartAsync();
        await far.InvokeAsync<LiveJoinedDto>("Join", session.Code, "Far away", true, "Adult");
        var remote = await far.InvokeAsync<LiveRunnerDto?>("Move", -33.9, 18.4, 5.0, 0.0);
        Assert.Equal((0d, 0d, true), (remote!.X, remote.Y, remote.IsTest));

        await phone.InvokeAsync("Leave");
        Assert.Equal(me.Id, await left.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("Far away", Assert.Single(await screen.InvokeAsync<List<LiveRunnerDto>>("Watch", session.Code)).Name);

        Assert.Equal(HttpStatusCode.NoContent, (await staff.DeleteAsync($"/api/live/{session.Code}")).StatusCode);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<HubException>(() => far.InvokeAsync<LiveRunnerDto?>("Move", -33.9, 18.4, 5.0, 1000.0));
        lock (seen)
        {
            Assert.NotEmpty(seen);
            Assert.All(seen, json => { Assert.DoesNotContain("29.8", json); Assert.DoesNotContain("33.9", json); });
        }
    }

    [Fact]
    public void Nothing_about_a_phone_is_left_after_it_goes_or_the_session_runs_out()
    {
        var now = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        var sessions = new LiveSessions();
        var session = sessions.Open(now)!;
        session.Join("a", "Kai", isTest: false);
        session.Join("b", "Sam", isTest: false);
        session.Move("a", Lat, Lon, 5, 0);
        session.Leave("a");
        Assert.Equal("Sam", Assert.Single(session.Everyone()).Name);
        session.Leave("b");
        Assert.False(session.KnowsAPlace); // the centre goes with the last phone

        // Three hours later it is removed once, so its phones are told once, and nobody can find it again.
        Assert.Empty(sessions.RemoveExpired(now.AddHours(2.9)));
        Assert.Same(session, Assert.Single(sessions.RemoveExpired(now.AddHours(3))));
        Assert.Empty(sessions.RemoveExpired(now.AddHours(3)));
        Assert.Null(sessions.Find(session.Code, now));
    }

    [Fact]
    public async Task A_player_who_is_not_fully_back_is_never_called_normal()
    {
        // Liam's recent jumps are above his recent tests, but still below his level before the injury.
        int liam = api.Id("Liam Petersen");
        var coach = (await api.Client("Coach").GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{liam}/summary"))!;
        Assert.Equal("Liam is training, but not fully available yet", coach.PlainVerdict);
        var self = (await api.Client("Athlete", liam).GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{liam}/summary"))!;
        Assert.Equal("You're training, but not fully available yet", self.PlainVerdict);
    }

    [Fact]
    public async Task A_coach_cannot_tell_a_refusal_from_missing_data()
    {
        // Dylan said no to wellness; Kayden only just joined. The coach reads the same words for both.
        var coach = api.Client("Coach");
        foreach (string name in new[] { "Dylan", "Kayden" })
        {
            var overview = (await coach.GetFromJsonAsync<SquadOverviewDto>("/api/squad/overview"))!;
            int id = overview.Players.Single(a => a.FirstName == name).Id;
            var summary = (await coach.GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{id}/summary"))!;
            Assert.Equal("Readiness status not available", summary.Reasons[0]);
        }
    }

    [Fact]
    public async Task Plain_sentences_reach_every_role_without_numbers_from_health_data()
    {
        int sipho = api.Id("Sipho Ndlovu");
        var coach = (await api.Client("Coach").GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{sipho}/summary"))!;
        Assert.Equal("Talk to Sipho today", coach.PlainVerdict);
        Assert.Equal(["Morning answers lower than usual", "Heart-rate variability as usual", "Jumping 4.5% lower than in recent tests"], coach.Domains.Select(d => d.Plain));
        Assert.Contains("Training about 1.6 times the usual amount", coach.LoadFlags.Select(f => f.Plain));

        var overview = (await api.Client("Coach").GetFromJsonAsync<SquadOverviewDto>("/api/squad/overview"))!;
        Assert.Equal("About normal", overview.Kpis.SquadTrainingPlain);
        var thabo = overview.Brief.Items.Single(i => i.Name == "Thabo Mkhize");
        Assert.Contains("Training load looks ordinary", thabo.Plain);
        Assert.Equal("easy", overview.Microcycle.First(d => d.Kind == "planned").Effort); // tomorrow is recovery
        // Dylan declined wellness tracking: a coach reads the same words as for any missing value.
        var dylan = (await api.Client("Coach").GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{api.Id("Dylan September")}/summary"))!;
        Assert.Equal("Morning answers: not available", dylan.Domains.Single(d => d.Domain == "Wellness").Plain);

        // Sipho reading about himself is spoken to, not about.
        Assert.Equal("Worth a chat with the staff today", (await api.Client("Athlete", sipho).GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{sipho}/summary"))!.PlainVerdict);

        var card = (await api.Client("Athlete", sipho).GetFromJsonAsync<MintCardDto>("/api/me/card"))!;
        Assert.Equal("Sipho Ndlovu", card.Name);
    }

    [Fact]
    public void A_phone_that_loses_its_connection_is_waited_for_and_one_that_leaves_is_not()
    {
        var now = new DateTime(2026, 12, 9, 16, 0, 0, DateTimeKind.Utc);
        var session = new LiveSession("ABC234", now.AddHours(3));
        var kai = session.Join("first connection", "Kai", isTest: false)!;
        session.Join("other phone", "Sam", isTest: false);
        session.Move("first connection", Lat, Lon, 5, 0);

        Assert.True(session.Lose("first connection", now)!.SignalLost);
        Assert.Empty(session.RemoveLost(now.AddSeconds(119)));
        Assert.Null(session.Resume("second connection", "somebody else's key"));
        var back = session.Resume("second connection", kai.ResumeKey)!;
        Assert.Equal((kai.Runner.Id, false), (back.Id, back.SignalLost));

        // The old connection's late goodbye changes nothing, and positions now arrive on the new one.
        Assert.Null(session.Leave("first connection"));
        Assert.Null(session.Move("first connection", Lat, Lon, 5, 1000));
        Assert.NotNull(session.Move("second connection", Lat, Lon, 5, 2000));

        // Gone for more than two minutes: forgotten, with its key.
        session.Lose("second connection", now);
        Assert.Equal([kai.Runner.Id], session.RemoveLost(now.AddSeconds(121)));
        Assert.Null(session.Resume("third connection", kai.ResumeKey));
        Assert.Equal("Sam", Assert.Single(session.Everyone()).Name);
        Assert.NotNull(session.Leave("other phone")); // pressed Stop: at once
        Assert.False(session.KnowsAPlace);
    }

    [Fact]
    public async Task Positions_saved_up_during_a_break_count_as_if_there_had_been_none()
    {
        var session = (await (await api.Client("Coach").PostAsync("/api/live", null)).Content.ReadFromJsonAsync<LiveSessionDto>())!;
        PhoneFixDto At(int second) => new(Lat + second * StepDeg, Lon, 5, second * 1000.0);
        await using var steady = api.Hub("/hubs/live", null);
        await steady.StartAsync();
        await steady.InvokeAsync<LiveJoinedDto>("Join", session.Code, "Steady", false, "Adult");
        LiveRunnerDto? expected = null;
        for (int t = 0; t <= 40; t++)
        {
            var fix = At(t);
            expected = await steady.InvokeAsync<LiveRunnerDto?>("Move", fix.Latitude, fix.Longitude, fix.AccuracyM, fix.TimeMs);
        }

        // The other phone sends ten seconds, has no connection for twenty, and is back with those twenty in its pocket.
        await using var before = api.Hub("/hubs/live", null);
        await before.StartAsync();
        var joined = await before.InvokeAsync<LiveJoinedDto>("Join", session.Code, "Broken", false, "Adult");
        await before.InvokeAsync<LiveRunnerDto?>("CatchUp", Enumerable.Range(0, 11).Select(At));
        await using var after = api.Hub("/hubs/live", null);
        await after.StartAsync();
        Assert.Equal(joined.Runner.Id, (await after.InvokeAsync<LiveRunnerDto?>("Resume", session.Code, joined.ResumeKey))!.Id);
        await after.InvokeAsync<LiveRunnerDto?>("CatchUp", Enumerable.Range(11, 20).Select(At));
        var last = await after.InvokeAsync<LiveRunnerDto?>("CatchUp", Enumerable.Range(31, 10).Select(At));

        Assert.Equal((expected!.DistanceM, expected.Kmh, expected.FastestKmh), (last!.DistanceM, last.Kmh, last.FastestKmh));
        Assert.Null(await after.InvokeAsync<LiveRunnerDto?>("Resume", session.Code, joined.ResumeKey)); // already taking part
    }
}
