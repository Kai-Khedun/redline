using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Redline.Api.Contracts;
using Redline.Api.Pulse;

namespace Redline.Api.Tests;

/// <summary>The Pulse: the committed SkillCorner replay, served over REST and the SignalR hub.</summary>
public sealed class PulseTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Hop = "HeadOfPerformance";
    private const string Coach = "Coach";

    private async Task<T> Get<T>(string role, string path) =>
        (await api.Client(role).GetFromJsonAsync<T>(path, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        }))!;

    private async Task<PulseReplayDto> Replay() => Assert.Single(await Get<List<PulseReplayDto>>(Coach, "/api/pulse"));

    [Fact]
    public async Task The_replay_is_labelled_as_open_data_with_fictional_names_and_staff_only()
    {
        var replay = await Replay();
        Assert.Equal("Replay: open tracking data (SkillCorner), player names fictional", replay.Title);
        Assert.Equal("Durban Breakers FC", replay.HomeTeam);

        var athlete = api.Client("Athlete", api.Id("Sipho Ndlovu"));
        Assert.Equal(HttpStatusCode.Forbidden, (await athlete.GetAsync("/api/pulse")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client(Coach).GetAsync("/api/pulse/999999")).StatusCode);

        // The replay session never shows up in the season: no microcycle code, no participations.
        var overview = await Get<SquadOverviewDto>(Hop, "/api/squad/overview");
        Assert.DoesNotContain(overview.Microcycle, d => d.Label.StartsWith("Replay", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_manifest_has_fictional_players_coverage_events_and_config_thresholds()
    {
        int id = (await Replay()).SessionId;
        string json = await api.Client(Coach).GetStringAsync($"/api/pulse/{id}");
        Assert.DoesNotContain("Melbourne", json);   // no real club names
        Assert.DoesNotContain("Auckland", json);
        var m = JsonSerializer.Deserialize<PulseManifestDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(32, m.Players.Count);
        Assert.Contains(m.Players, p => p.DisplayName == "Tshepo Maseko" && p.Team == "Home");
        // Storyline players a viewer has just seen flagged in the Command Centre don't appear in the open-data replay.
        Assert.DoesNotContain(m.Players, p => p.DisplayName is "Sipho Ndlovu" or "Thabo Mkhize");
        Assert.Equal(10, m.FrameRateHz);
        Assert.InRange(m.TrackedShare, 0.68, 0.70);                       // 69% of playing time has tracking
        Assert.InRange(m.Coverage.Sum(c => c.EndIndex - c.StartIndex + 1) - m.TrackedShare * m.FrameCount, -30, 30);
        Assert.Contains(m.Events, e => e.Kind == "kick-off");
        Assert.Contains(m.Events, e => e.Kind == "second-half");
        Assert.Equal(7.0, m.Thresholds.SprintThresholdMs);
        Assert.Equal(1.0, m.Thresholds.DecisionLagS, 9);
        Assert.All(m.Players, p => Assert.InRange(p.DetectedShare, 0, 1));
    }

    [Fact]
    public async Task The_moments_are_each_players_best_and_believable()
    {
        int id = (await Replay()).SessionId;
        var m = await Get<PulseManifestDto>(Coach, $"/api/pulse/{id}");
        Assert.Equal(["Burst", "Sprint", "Stop"], m.Moments.Select(x => x.Kind).Distinct().Order());
        foreach (var kind in m.Moments.GroupBy(x => x.Kind))
        {
            Assert.Equal(6, kind.Count());
            Assert.Equal(6, kind.Select(x => x.ObjectId).Distinct().Count()); // six different players
        }
        Assert.All(m.Moments, x =>
        {
            Assert.True(x.StartIndex <= x.PeakIndex && x.PeakIndex <= x.EndIndex);
            Assert.InRange(x.X, -m.PitchLengthM / 2 - 3, m.PitchLengthM / 2 + 3);
            Assert.InRange(x.Y, -m.PitchWidthM / 2 - 3, m.PitchWidthM / 2 + 3);
            Assert.InRange(Math.Max(x.FromMs, x.ToMs), 2, 34 / 3.6); // camera-seen only: no off-camera 36 km/h
            Assert.Equal(41, x.SpeedCurveMs.Count);                  // 4 s either side, five a second
        });
        Assert.All(m.Moments.Where(x => x.Kind == "Burst"), x =>
        {
            Assert.True((x.ToMs - x.FromMs) / x.DurationS >= 3);
            Assert.True(x.ToMs <= 10.18 - (10.18 - x.FromMs) * Math.Exp(-9.94 * x.DurationS / 10.18) + 0.02); // the cut-off, plus rounding
        });
        Assert.All(m.Moments.Where(x => x.Kind == "Stop"), x => Assert.InRange((x.FromMs - x.ToMs) / x.DurationS, 3, 6.35));
        Assert.All(m.Moments.Where(x => x.Kind == "Sprint"), x => Assert.InRange(x.ToMs, 7, 34 / 3.6));
        Assert.Equal((2.0, 4.0), (m.Thresholds.WalkMaxSpeedMs, m.Thresholds.JogMaxSpeedMs));
    }

    [Fact]
    public async Task Slow_motion_sends_a_quarter_of_the_frames()
    {
        var dataset = (await api.Service<ReplayLibrary>().GetAsync((await Replay()).SessionId, CancellationToken.None))!;
        var playback = new PulsePlayback(dataset);
        PulseStream.JumpTo(playback, dataset.Moments[0].PeakIndex - 20); // the camera saw a moment from start to end, so there is no cut-away
        playback.Playing = true;
        PulseStream.SetSpeed(playback, 0.25);
        int start = playback.LastSent;
        for (double s = 0; s < 4 - 1e-9; s += PulseStream.TickS)
        {
            Assert.Null(PulseStream.Advance(playback, PulseStream.TickS).Cutaway);
        }
        Assert.InRange(playback.LastSent - start, 9, 10); // 4 s at a quarter speed is 1 s of match: 10 frames at 10 Hz
    }

    [Fact]
    public async Task Live_meters_at_the_end_of_the_replay_match_the_post_session_summary()
    {
        // Brief §4.3 AC: meter totals at the end of the replay match the backend's post-session summary within ±1%.
        int id = (await Replay()).SessionId;
        var summary = await Get<PulseSummaryDto>(Coach, $"/api/pulse/{id}/summary");
        var dataset = (await api.Service<ReplayLibrary>().GetAsync(id, CancellationToken.None))!;

        var playback = new PulsePlayback(dataset) { Speed = 16 };
        PulseStream.JumpTo(playback, 0);
        playback.Playing = true;
        PulseBatchDto batch;
        int batches = 0, cutaways = 0, withMeters = 0;
        do
        {
            batch = PulseStream.Advance(playback, PulseStream.TickS);
            batches++;
            cutaways += batch.Cutaway is null ? 0 : 1;
            withMeters += batch.Meters is null ? 0 : 1;
        }
        while (!batch.Ended);

        Assert.True(cutaways > 50, $"expected the broadcast cut-aways to be skipped and reported, got {cutaways}");
        Assert.InRange(batches, 1000, 4000);   // ~97 min of play at 16× in 100 ms ticks, minus skipped cut-aways
        Assert.InRange(withMeters, batches / PulseStream.BatchesPerMeters, batches / PulseStream.BatchesPerMeters + 1); // the heavy part: every third, and the last
        Assert.Equal(summary.Players.Count, batch.Meters!.Count);
        foreach (var total in summary.Players)
        {
            var live = batch.Meters!.Single(m => m.ObjectId == total.ObjectId);
            AssertWithinOnePercent(total.DistanceM, live.DistanceM);
            AssertWithinOnePercent(total.WalkDistanceM, live.WalkDistanceM);
            AssertWithinOnePercent(total.JogDistanceM, live.JogDistanceM);
            Assert.True(live.WalkDistanceM + live.JogDistanceM + live.HsrDistanceM + live.SprintDistanceM <= live.DistanceM + 0.5);
            AssertWithinOnePercent(total.HsrDistanceM, live.HsrDistanceM);
            AssertWithinOnePercent(total.SprintDistanceM, live.SprintDistanceM);
            Assert.Equal(total.HsrEfforts, live.HsrEfforts);
            Assert.Equal(total.SprintEfforts, live.SprintEfforts);
            Assert.Equal(total.Accels, live.Accels);
            Assert.Equal(total.Decels, live.Decels);
            Assert.Equal(total.PeakSpeedMs, live.PeakSpeedMs);
            AssertWithinOnePercent(total.EstimatedDistanceM, live.EstimatedDistanceM);
        }
    }

    [Fact]
    public async Task The_hub_streams_frames_and_ends_on_the_summary_totals()
    {
        int id = (await Replay()).SessionId;
        var summary = await Get<PulseSummaryDto>(Coach, $"/api/pulse/{id}/summary");
        var batches = new List<PulseBatchDto>();
        var ended = new TaskCompletionSource<PulseBatchDto>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var hub = api.PulseHub(Coach);
        hub.On<PulseBatchDto>("frames", b =>
        {
            lock (batches) { batches.Add(b); }
            if (b.Ended) { ended.TrySetResult(b); }
        });
        await hub.StartAsync();
        var joined = await hub.InvokeAsync<PulseJoinedDto>("JoinSession", id);
        Assert.Equal(id, joined.SessionId);

        // Jump to 8 s before the end, play at 16×, and wait for the final batch.
        await hub.InvokeAsync("Seek", (joined.FrameCount - 80) / joined.FrameRateHz);
        await hub.InvokeAsync("SetSpeed", 16);
        await hub.InvokeAsync("Play");
        var last = await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));

        lock (batches)
        {
            Assert.True(batches[0].Reset);                                  // the join sends the first frame
            Assert.Equal(22, batches[0].Frames.Single().P.Length / PulseStream.PlayerStride); // 22 players: id, x, y, detected, speed
            Assert.Contains(batches, b => b.Frames.Count > 1);               // 16× sends several frames per tick
        }
        Assert.False(last.Playing);
        foreach (var total in summary.Players)
        {
            AssertWithinOnePercent(total.DistanceM, last.Meters!.Single(m => m.ObjectId == total.ObjectId).DistanceM);
        }
        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync("SetSpeed", 3));
    }

    [Fact]
    public async Task The_page_is_told_when_the_replay_pauses_and_when_a_paused_replay_changes_speed()
    {
        // Without this the button keeps saying "Pause" and the match can't be started again.
        int id = (await Replay()).SessionId;
        var batches = System.Threading.Channels.Channel.CreateUnbounded<PulseBatchDto>();
        await using var hub = api.PulseHub(Coach);
        hub.On<PulseBatchDto>("frames", b => batches.Writer.TryWrite(b));
        async Task<PulseBatchDto> Next(Func<PulseBatchDto, bool> wanted)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                var batch = await batches.Reader.ReadAsync(timeout.Token);
                if (wanted(batch)) { return batch; }
            }
        }
        await hub.StartAsync();
        await hub.InvokeAsync<PulseJoinedDto>("JoinSession", id);
        await hub.InvokeAsync("Play");
        await Next(b => b.Playing && b.Frames.Count > 0);

        await hub.InvokeAsync("Pause");
        var paused = await Next(b => !b.Playing);
        Assert.False(paused.Ended);

        await hub.InvokeAsync("SetSpeed", 4);
        var faster = await Next(b => b.Speed == 4);
        Assert.False(faster.Playing);
        Assert.Equal(paused.Index, faster.Index); // still standing where it paused

        await hub.InvokeAsync("Play");
        Assert.True((await Next(b => b.Playing && b.Frames.Count > 0)).Index > paused.Index);
    }

    [Fact]
    public async Task Athletes_cannot_open_the_hub()
    {
        await using var hub = api.PulseHub("Athlete", api.Id("Sipho Ndlovu"));
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await hub.StartAsync();
            await hub.InvokeAsync<PulseJoinedDto>("JoinSession", (await Replay()).SessionId);
        });
    }

    [Fact]
    public async Task The_hub_refuses_a_connection_without_a_token()
    {
        await using var hub = api.PulseHub(null);
        await Assert.ThrowsAnyAsync<Exception>(() => hub.StartAsync());
    }

    [Fact]
    public async Task A_heatmap_adds_up_to_the_players_tracked_time()
    {
        int id = (await Replay()).SessionId;
        var m = await Get<PulseManifestDto>(Coach, $"/api/pulse/{id}");
        var keeper = m.Players.First(p => p.Role == "GK" && p.Team == "Home");
        var heat = await Get<PulseHeatmapDto>(Coach, $"/api/pulse/{id}/heatmap/{keeper.ObjectId}");

        Assert.Equal(21 * 14, heat.SecondsPerCell.Count);                   // 5 m cells on 105 × 68 m
        Assert.Equal(heat.TrackedSeconds, heat.SecondsPerCell.Sum(), 0);
        Assert.InRange(heat.DetectedSeconds, 0, heat.TrackedSeconds);
        // Second-half positions are mirrored (teams change ends), so a goalkeeper's time sits in one third, not both.
        double Third(int firstColumn) => Enumerable.Range(0, heat.Rows).Sum(r => Enumerable.Range(firstColumn, 7).Sum(c => heat.SecondsPerCell[r * heat.Columns + c]));
        Assert.True(Math.Max(Third(0), Third(14)) / heat.TrackedSeconds > 0.9);
        Assert.True(Math.Min(Third(0), Third(14)) / heat.TrackedSeconds < 0.05);
    }

    private static void AssertWithinOnePercent(double expected, double actual) =>
        Assert.True(Math.Abs(actual - expected) <= Math.Max(0.01 * Math.Abs(expected), 0.1), $"live {actual} vs summary {expected}");
}
