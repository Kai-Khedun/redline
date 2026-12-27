using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Api.Live;
using Redline.Api.Vests;
using Redline.Domain;

namespace Redline.Api.Tests;

/// <summary>Live trackers over real HTTP, with simulated vests: shown when they may be, thrown away when they may not.</summary>
[Trait("Category", "Integration")]
public sealed class TrackersApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const double Lat = -29.8285, Lon = 31.0304, MetresPerDegree = 111_195;
    private HttpClient Staff => api.Client("HeadOfPerformance");

    private async Task<HttpResponseMessage> Send(string key, params TrackerFixDto[] fixes)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/track") { Content = JsonContent.Create(new TrackerBatchDto(fixes)) };
        request.Headers.Add("X-Tracker-Key", key);
        return await api.Anonymous().SendAsync(request);
    }

    private async Task<TrackerAnswerDto> Answer(string key, params TrackerFixDto[] fixes)
    {
        var response = await Send(key, fixes);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TrackerAnswerDto>())!;
    }

    private async Task<TrackerKeyDto> NewTracker(string name, int athleteId)
    {
        var response = await Staff.PostAsJsonAsync("/api/trackers", new NewTrackerDto(name, athleteId));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TrackerKeyDto>())!;
    }

    private async Task<string> OpenSession() => (await (await Staff.PostAsync("/api/live", null)).Content.ReadFromJsonAsync<LiveSessionDto>())!.Code;

    [Fact]
    public async Task Twenty_vests_send_ten_readings_a_second_and_the_screen_shows_them_all()
    {
        const int vests = 20, seconds = 20;
        string code = await OpenSession();
        Assert.Equal(HttpStatusCode.NoContent, (await api.Client("Coach").PostAsJsonAsync($"/api/live/{code}/trackers", new LiveSwitchDto(true))).StatusCode);
        await using var screen = api.Hub("/hubs/live", "Coach");
        var last = new ConcurrentDictionary<string, LiveRunnerDto>();
        int messages = 0;
        var leaked = new ConcurrentBag<string>();
        screen.On<JsonElement>("runner", json =>
        {
            string text = json.GetRawText();
            if (text.Contains("29.8", StringComparison.Ordinal) || text.Contains("31.03", StringComparison.Ordinal)) leaked.Add(text);
            var runner = json.Deserialize<LiveRunnerDto>(JsonSerializerOptions.Web)!;
            last[runner.Name] = runner;
            Interlocked.Increment(ref messages);
        });
        await screen.StartAsync();
        await screen.InvokeAsync<List<LiveRunnerDto>>("Watch", code);

        var players = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Players.Where(p => p.Consented).Take(vests).ToList();
        var keys = new List<string>();
        foreach (var player in players)
        {
            keys.Add((await NewTracker($"Tracker {player.ShirtNumber}", player.Id)).Key);
        }
        // Everyone jogs north side by side at 3 m/s, so after 20 s each has gone 60 m.
        for (int s = 0; s < seconds; s++)
        {
            await Task.WhenAll(keys.Select((key, v) => Answer(key, [.. Enumerable.Range(s * SimulatedPlayer.RateHz, SimulatedPlayer.RateHz)
                .Select(i => new TrackerFixDto(1_797_000_000_000 + i * 100, Lat + 0.3 * i / MetresPerDegree, Lon + v * 0.00002, 1.5))])));
        }
        // The last messages may still be on their way to the screen: a busy computer needs more than a moment.
        for (int i = 0; i < 300 && (last.Count < players.Count || last.Values.Any(r => r.DistanceM < 56)); i++)
        {
            await Task.Delay(100);
        }
        await Staff.PostAsJsonAsync($"/api/live/{code}/trackers", new LiveSwitchDto(false)); // before any check can fail, or it would let the other tests' trackers in

        Assert.Equal(players.Select(p => p.Name).Order(), last.Keys.Order());
        Assert.All(last.Values, r => { Assert.True(r is { Number: not null, IsTest: false, SignalLost: false }); Assert.InRange(r.DistanceM, 56, 61); Assert.InRange(r.Kmh!.Value, 10.5, 11.1); });
        Assert.InRange(messages, vests * seconds, vests * seconds * 2 + vests); // two a second each, not ten
        Assert.Empty(leaked); // metres only, never a place

        Assert.Empty(await screen.InvokeAsync<List<LiveRunnerDto>>("Watch", code));
        Assert.False(api.Service<LiveSessions>().Find(code, DateTime.UtcNow)!.KnowsAPlace);
    }

    [Fact]
    public async Task A_key_is_shown_once_belongs_to_one_player_and_stops_working_when_taken_away()
    {
        int sipho = api.Id("Sipho Ndlovu");
        var made = await NewTracker("Sticker 7", sipho);
        Assert.Equal(("Sticker 7", "Sipho Ndlovu", null), (made.Tracker.Name, made.Tracker.Player, made.Tracker.HeardUtc));
        await using var db = api.NewDb();
        var stored = await db.Devices.AsNoTracking().SingleAsync(d => d.Id == made.Tracker.Id);
        Assert.Equal(64, stored.KeyHash!.Length);
        Assert.DoesNotContain(made.Key[4..], stored.KeyHash, StringComparison.Ordinal);
        Assert.DoesNotContain(made.Key, await Staff.GetStringAsync("/api/trackers"), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await Staff.PostAsJsonAsync("/api/trackers", new NewTrackerDto("Sticker 7", sipho))).StatusCode);

        var here = new TrackerFixDto(1_797_000_000_000, Lat, Lon, 2);
        var answer = await Answer(made.Key, here);
        Assert.Equal((false, "No live session is letting trackers in."), (answer.Shown, answer.Why));
        Assert.NotNull((await Staff.GetFromJsonAsync<List<TrackerDto>>("/api/trackers"))!.Single(t => t.Id == made.Tracker.Id).HeardUtc); // but staff can see it works

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("rlt_guess", here)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(made.Key)).StatusCode);
        // The key opens nothing else.
        var asked = new HttpRequestMessage(HttpMethod.Get, $"/api/athletes/{sipho}/load");
        asked.Headers.Add("X-Tracker-Key", made.Key);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().SendAsync(asked)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Staff.DeleteAsync($"/api/trackers/{made.Tracker.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(made.Key, here)).StatusCode);
        // It never touched the player's vest, and removing trackers can't remove one.
        var vest = await db.Devices.AsNoTracking().SingleAsync(d => d.AthleteId == sipho && d.Type == DeviceType.GpsVest);
        await Staff.DeleteAsync($"/api/trackers/{vest.Id}");
        Assert.True(await db.Devices.AnyAsync(d => d.Id == vest.Id));
    }

    [Fact]
    public async Task Taking_consent_back_takes_the_dot_off_the_screen_at_the_next_reading()
    {
        int last = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Players[^1].Id;
        var made = await NewTracker("Consent test", last);
        string code = await OpenSession();
        await Staff.PostAsJsonAsync($"/api/live/{code}/trackers", new LiveSwitchDto(true));
        Assert.True((await Answer(made.Key, new TrackerFixDto(0, Lat, Lon, 2))).Shown);
        var session = api.Service<LiveSessions>().Find(code, DateTime.UtcNow)!;
        Assert.Single(session.Everyone());

        await using var db = api.NewDb();
        db.ConsentRecords.Add(new ConsentRecord { AthleteId = last, ConsentType = ConsentType.GpsPerformance, Granted = false, Version = "test", TimestampUtc = DateTime.UtcNow, GivenBy = ConsentGivenBy.Self });
        await db.SaveChangesAsync();
        api.InvalidateCache();
        Assert.False((await Answer(made.Key, new TrackerFixDto(1000, Lat, Lon, 2))).Shown);
        Assert.Empty(session.Everyone());
        Assert.Equal(HttpStatusCode.Conflict, (await Staff.PostAsJsonAsync("/api/trackers", new NewTrackerDto("Another", last))).StatusCode);

        // A yes to the older text, which didn't mention live trackers, isn't a yes to being watched live.
        db.ConsentRecords.Add(new ConsentRecord { AthleteId = last, ConsentType = ConsentType.GpsPerformance, Granted = true, Version = "2026.2", TimestampUtc = DateTime.UtcNow, GivenBy = ConsentGivenBy.Self });
        await db.SaveChangesAsync();
        api.InvalidateCache();
        var player = (await Staff.GetFromJsonAsync<VestDeskDto>("/api/vests"))!.Players.Single(p => p.Id == last);
        Assert.Equal((true, false), (player.Consented, player.AgreedToLive));
        Assert.False((await Answer(made.Key, new TrackerFixDto(2000, Lat, Lon, 2))).Shown);
        await Staff.DeleteAsync($"/api/live/{code}"); // or it would let the other tests' trackers in
    }

    [Fact]
    public async Task Simulated_vests_move_are_labelled_and_leave_when_switched_off()
    {
        string code = await OpenSession();
        Assert.Equal(HttpStatusCode.NoContent, (await Staff.PostAsJsonAsync($"/api/live/{code}/simulation", new LiveSwitchDto(true))).StatusCode);
        var session = api.Service<LiveSessions>().Find(code, DateTime.UtcNow)!;
        for (int i = 0; i < 80 && session.Everyone().Count(r => r.DistanceM > 3) < 8; i++)
        {
            await Task.Delay(100);
        }
        var dots = session.Everyone();
        Assert.Equal(10, dots.Count);
        Assert.All(dots, r => { Assert.True(r is { IsTest: true, Number: >= 1 and <= 10 } && r.Name.StartsWith("Simulated", StringComparison.Ordinal)); Assert.InRange(Math.Abs(r.X), 0, 60); Assert.InRange(Math.Abs(r.Y), 0, 40); });
        Assert.True(dots.Count(r => r.DistanceM > 3) >= 8);
        await Staff.PostAsJsonAsync($"/api/live/{code}/simulation", new LiveSwitchDto(false));
        Assert.Empty(session.Everyone());
    }

    [Fact]
    public async Task Only_the_head_of_performance_hands_out_keys_and_only_staff_switch_trackers_on()
    {
        string code = await OpenSession();
        foreach (var (role, id) in new (string, int?)[] { ("Coach", null), ("Physio", null), ("Athlete", api.Id("Sipho Ndlovu")) })
        {
            using var other = api.Client(role, id);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/trackers")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/api/trackers", new NewTrackerDto("Mine", 1))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync("/api/trackers/1")).StatusCode);
        }
        using var athlete = api.Client("Athlete", api.Id("Sipho Ndlovu"));
        Assert.Equal(HttpStatusCode.Forbidden, (await athlete.PostAsJsonAsync($"/api/live/{code}/trackers", new LiveSwitchDto(true))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().PostAsJsonAsync($"/api/live/{code}/simulation", new LiveSwitchDto(true))).StatusCode);
    }

    [Fact]
    public void A_vest_that_goes_quiet_is_forgotten_after_two_minutes()
    {
        var now = new DateTime(2026, 12, 9, 16, 0, 0, DateTimeKind.Utc);
        var session = new LiveSession("ABC234", now.AddHours(3));
        session.Receive(new VestSender("1", "Kai", 9, false), [new PhoneFixDto(Lat, Lon, 2, 0)], now);
        Assert.Empty(session.RemoveLost(now.AddSeconds(119)));
        Assert.Single(session.RemoveLost(now.AddSeconds(121)));
        Assert.False(session.KnowsAPlace);
    }
}
