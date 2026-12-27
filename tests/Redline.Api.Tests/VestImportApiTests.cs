using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics;
using Redline.Api.Contracts;
using Redline.Api.Vests;
using Redline.Domain;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Tests;

/// <summary>Importing a squad's vest file: read, matched, saved, undone, and never without consent.</summary>
[Trait("Category", "Integration")]
public sealed class VestImportApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const double MetresPerDegree = 111_195;
    private HttpClient Staff => api.Client("HeadOfPerformance");

    private static async Task<HttpResponseMessage> Upload(HttpClient client, string text, string fileName = "squad.csv")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/vests/files") { Content = new StringContent(text, System.Text.Encoding.UTF8, "text/csv") };
        request.Headers.Add("X-File-Name", Uri.EscapeDataString(fileName));
        return await client.SendAsync(request);
    }

    private static async Task<List<VestRowDto>> Read(HttpClient client, string text, string fileName = "squad.csv")
    {
        var response = await Upload(client, text, fileName);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<List<VestRowDto>>())!;
    }

    /// <summary>A minute at 3 m/s and then 5 s at 8 m/s, ten readings a second.</summary>
    private static string OneRunner(string vest, string name)
    {
        double Metres(double t) => t <= 60 ? 3 * t : 180 + 8 * (t - 60);
        return $"# DeviceId : {vest}\n# Athlete: \"{name}\"\nSeconds,Latitude,Longitude\n" + string.Join('\n', Enumerable.Range(0, 651)
            .Select(i => FormattableString.Invariant($"{i / 10.0},{-0.5 + Metres(i / 10.0) / MetresPerDegree},6.5")));
    }

    [Fact]
    public void The_totals_of_a_simulated_session_agree_with_what_really_happened()
    {
        // Ten minutes from the simulator, which knows how far it really went. GPS wander adds a little and smoothing takes a
        // little off; more than 3% would mean something in the chain is wrong.
        for (int seed = 1; seed <= 5; seed++)
        {
            var player = new SimulatedPlayer(seed);
            var fixes = Enumerable.Range(0, 6001).Select(i =>
            {
                var (x, y) = player.Step();
                return new FileFix(i / 10.0, -0.5 + y / MetresPerDegree, 6.5 + x / MetresPerDegree, null);
            }).ToList();
            var totals = VestReading.Totals(fixes, AnalyticsConfig.Default, out string? problem);
            Assert.Null(problem);
            Assert.InRange(totals!.Load.TotalDistanceM / player.TrueDistanceM, 0.97, 1.03);
            Assert.Equal("Good", totals.Coverage.Grade.ToString());
        }
    }

    [Fact]
    public async Task A_file_is_matched_saved_and_undone()
    {
        int sipho = api.Id("Sipho Ndlovu");
        var desk = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!;
        string vest = desk.Players.Single(p => p.Id == sipho).Vest!;

        var row = Assert.Single(await Read(Staff, OneRunner(vest.ToLowerInvariant(), "Somebody Else")));
        Assert.Equal((sipho, "Vest"), (row.AthleteId, row.MatchedBy)); // the vest counts more than the name
        // By hand: 60 s × 3 m/s + 5 s × 8 m/s = 220 m; about 40 m of it sprinting (over 7 m/s), at 28.8 km/h.
        Assert.InRange(row.Totals!.DistanceM, 218, 222);
        Assert.InRange(row.Totals.SprintM, 36, 41);
        Assert.Equal((1, 1, 28.8), (row.Totals.Sprints, row.Totals.Minutes, row.Totals.TopSpeedKmh));

        await using var db = api.NewDb();
        int sessions = await db.Sessions.CountAsync(), parts = await db.SessionParticipations.CountAsync(), gps = await db.GpsSummaries.CountAsync();
        var save = new VestSaveDto(null, new VestNewSessionDto(desk.Today, "Training"), [new VestChoiceDto(row.Id, sipho)], RememberVests: true);
        var response = await Staff.PostAsJsonAsync("/api/vests/imports", save);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var saved = (await response.Content.ReadFromJsonAsync<VestSavedDto>())!;
        Assert.Equal((1, desk.Today), (saved.Players, saved.SessionDate));

        var stored = await db.GpsSummaries.AsNoTracking().SingleAsync(g => g.VestImportId == saved.ImportId);
        Assert.Equal((10d, AnalyticsDefaults.SprintThresholdMs, null, DataQuality.Good), (stored.SampleRateHz, stored.SprintThresholdMs, stored.PlayerLoad, stored.DataQuality));
        var part = await db.SessionParticipations.AsNoTracking().SingleAsync(p => p.VestImportId == saved.ImportId);
        Assert.Equal((1, null, null), (part.DurationMin, part.Rpe, part.SrpeLoad)); // no rating yet: missing, not zero
        // It shows in the player's own load at once.
        var load = (await Staff.GetFromJsonAsync<LoadViewDto>($"/api/athletes/{sipho}/load"))!;
        Assert.Contains(load.GpsSessions, g => g.Title == "Training (from vests)" && Math.Abs(g.TotalDistanceM - 220) < 2);
        // The same recording can't be saved twice, and the session now has his numbers.
        Assert.Equal(HttpStatusCode.Conflict, (await Staff.PostAsJsonAsync("/api/vests/imports", save)).StatusCode);
        Assert.Contains(sipho, (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Sessions.Single(s => s.Id == stored.SessionId).HasNumbers);

        Assert.Equal(HttpStatusCode.NoContent, (await Staff.DeleteAsync($"/api/vests/imports/{saved.ImportId}")).StatusCode);
        Assert.Equal((sessions, parts, gps), (await db.Sessions.CountAsync(), await db.SessionParticipations.CountAsync(), await db.GpsSummaries.CountAsync()));
        Assert.Equal(["Write", "Delete"], await db.AuditLogs.Where(a => a.Entity == "VestImport:1 players").OrderBy(a => a.Id).Select(a => a.Action).ToListAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Staff.DeleteAsync($"/api/vests/imports/{saved.ImportId}")).StatusCode);
    }

    [Fact]
    public async Task Undoing_keeps_a_rating_the_player_gave_in_the_meantime()
    {
        int kagiso = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Players.First(p => p.Consented && p.Id != api.Id("Sipho Ndlovu")).Id;
        var row = Assert.Single(await Read(Staff, OneRunner("BRAND-NEW-1", "")));
        Assert.Null(row.AthleteId);
        var today = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Today;
        var saved = await (await Staff.PostAsJsonAsync("/api/vests/imports", new VestSaveDto(null, new VestNewSessionDto(today.AddDays(-1), "Recovery"), [new VestChoiceDto(row.Id, kagiso)], true)))
            .Content.ReadFromJsonAsync<VestSavedDto>();
        // The new vest is his from now on: the next file matches by itself.
        Assert.Equal((kagiso, "Vest"), (await Read(Staff, OneRunner("brand-new-1", ""))).Select(r => (r.AthleteId!.Value, r.MatchedBy)).Single());

        await using var db = api.NewDb();
        await db.SessionParticipations.Where(p => p.VestImportId == saved!.ImportId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Rpe, 4));
        await Staff.DeleteAsync($"/api/vests/imports/{saved!.ImportId}");
        Assert.Equal(4, (await db.SessionParticipations.AsNoTracking().SingleAsync(p => p.AthleteId == kagiso && p.Session.Title == "Recovery (from vests)")).Rpe);
        Assert.False(await db.GpsSummaries.AnyAsync(g => g.VestImportId == saved.ImportId));
    }

    [Fact]
    public async Task Without_consent_nothing_is_worked_out_or_saved()
    {
        // In the demo squad everyone has agreed, so one player takes it back first.
        int last = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Players[^1].Id;
        await using (var db = api.NewDb())
        {
            db.ConsentRecords.Add(new ConsentRecord
            {
                AthleteId = last, ConsentType = ConsentType.GpsPerformance, Granted = false, Version = "test", TimestampUtc = DateTime.UtcNow, GivenBy = ConsentGivenBy.Self,
            });
            await db.SaveChangesAsync();
            api.InvalidateCache();
        }
        var desk = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!;
        var no = desk.Players.Single(p => !p.Consented);
        Assert.Equal(last, no.Id);
        var row = Assert.Single(await Read(Staff, OneRunner("UNKNOWN", no.Name)));
        Assert.Equal((no.Id, "Name", null), (row.AthleteId, row.MatchedBy, row.Totals));
        Assert.Contains("hasn't agreed", row.Problem, StringComparison.Ordinal);

        // Choosing that player by hand for somebody's recording is refused as well.
        var unknown = Assert.Single(await Read(Staff, OneRunner("UNKNOWN", "")));
        var response = await Staff.PostAsJsonAsync("/api/vests/imports", new VestSaveDto(null, new VestNewSessionDto(desk.Today, "Training"), [new VestChoiceDto(unknown.Id, no.Id)], true));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("hasn't agreed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_example_file_goes_all_the_way_and_says_it_is_simulated()
    {
        string file = await Staff.GetStringAsync("/api/vests/example");
        var rows = await Read(Staff, file, ExampleFile.FileName);
        Assert.Equal(8, rows.Count);
        Assert.All(rows, r => Assert.True(r is { Simulated: true, Totals.Minutes: 15 }));
        Assert.Equal(["Good", "Good", "Fair", "Good", "Good", "Good", "Good", "Good"], rows.Select(r => r.Totals!.Quality)); // 20 s of 15 min lost: 2%
        Assert.All(rows, r => Assert.InRange(r.Totals!.TopSpeedKmh, 18, 34));
        Assert.Equal([.. Enumerable.Repeat("Vest", 7), null], rows.Select(r => r.MatchedBy));

        // A session everybody already has numbers for is refused, by name, and nothing changes.
        var desk = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!;
        var full = desk.Sessions.First(s => s.HasNumbers.Contains(rows[0].AthleteId!.Value));
        var refused = await Staff.PostAsJsonAsync("/api/vests/imports", new VestSaveDto(full.Id, null, [new VestChoiceDto(rows[0].Id, rows[0].AthleteId!.Value)], true));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("already has GPS numbers", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_head_of_performance_imports_and_only_their_own_uploads()
    {
        foreach (var (role, id) in new (string, int?)[] { ("Coach", null), ("Physio", null), ("Athlete", api.Id("Sipho Ndlovu")) })
        {
            using var other = api.Client(role, id);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/vests")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Upload(other, OneRunner("1", ""))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync("/api/vests/imports/1")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/vests")).StatusCode);

        var today = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Today;
        Task<HttpResponseMessage> Save(string id, DateOnly day) => Staff.PostAsJsonAsync("/api/vests/imports", new VestSaveDto(null, new VestNewSessionDto(day, "Training"), [new VestChoiceDto(id, api.Id("Sipho Ndlovu"))], false));
        Assert.Equal(HttpStatusCode.Conflict, (await Save("made-up", today)).StatusCode);
        string mine = Assert.Single(await Read(Staff, OneRunner("1", ""))).Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(mine, today.AddDays(1))).StatusCode); // not in the future
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(Staff, "Player,Distance\nSipho,7000")).StatusCode);
        // A phone's recording, once a second, is too slow for a player's sprint numbers.
        string slow = "Seconds,Latitude,Longitude\n" + string.Join('\n', Enumerable.Range(0, 120).Select(i => FormattableString.Invariant($"{i},{-0.5 + 3 * i / MetresPerDegree},6.5")));
        var row = Assert.Single(await Read(Staff, slow));
        Assert.Null(row.Totals);
        Assert.Contains("Recorded 1 times a second", row.Problem, StringComparison.Ordinal);
    }
}
