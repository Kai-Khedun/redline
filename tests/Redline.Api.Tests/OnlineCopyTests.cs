using System.Text.Json;
using Redline.Api.Data;
using Redline.Api.Planner;
using Redline.Api.Pulse;
using Redline.Domain;

namespace Redline.Api.Tests;

/// <summary>The online copy (docs/ONLINE.md) works from files the API writes. They must hold the same match and the same rules.</summary>
public sealed class OnlineCopyTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    /// <summary>Compare every 97th frame: a prime, so the check never falls in step with the 10 frames a second.</summary>
    private const int CheckEveryFrames = 97;

    [Fact]
    public async Task A_match_read_back_from_its_file_shows_exactly_what_the_server_sends()
    {
        var library = api.Service<ReplayLibrary>();
        var original = (await library.GetAsync((await library.ListAsync(default)).Single().SessionId, default))!;
        using var file = new MemoryStream();
        ReplayFile.Write(file, original);
        var copy = ReplayFile.Read(file.ToArray());

        Assert.Equal(original.FrameCount, copy.FrameCount);
        Assert.Equal(original.LastTrackedIndex, copy.LastTrackedIndex);
        for (int i = 0; i < original.FrameCount; i += CheckEveryFrames)
        {
            Assert.Equal(original.Tracked[i], copy.Tracked[i]);
            Assert.Equal(Json(PulseStream.Frame(original, i)), Json(PulseStream.Frame(copy, i)));
            Assert.Equal(Json(PulseStream.Meters(original, i)), Json(PulseStream.Meters(copy, i)));
        }
        // The same playback, too: a jump, then a second at 16×.
        Assert.Equal(Json(PlaySome(original)), Json(PlaySome(copy)));
    }

    [Fact]
    public async Task The_planner_file_has_no_training_history_for_a_player_who_has_not_agreed_to_share_it()
    {
        // Everyone in the demo squad has agreed to share GPS and performance data, so one player changes their mind here.
        int ruan = api.Id("Ruan Steyn");
        await using (var db = api.NewDb())
        {
            db.ConsentRecords.Add(new ConsentRecord
            {
                AthleteId = ruan, ConsentType = ConsentType.GpsPerformance, Granted = false, Version = "2026.1", TimestampUtc = DateTime.UtcNow, GivenBy = ConsentGivenBy.Self,
            });
            await db.SaveChangesAsync();
        }
        api.InvalidateCache();
        var data = await api.Service<SquadDataCache>().GetAsync(default);
        var input = PlannerEndpoints.InputFrom(data);

        Assert.Equal(data.Athletes.Count, input.Athletes.Count);
        var withoutConsent = Assert.Single(input.Athletes, a => !a.Consented);
        Assert.Equal(ruan, withoutConsent.AthleteId);
        Assert.Empty(withoutConsent.Sessions);
        // The medical team plans an injured player's week, so his training stays out of the file as well.
        Assert.Empty(Assert.Single(input.Athletes, a => a.IsUnavailable).Sessions);
        Assert.All(input.Athletes.Where(a => a.Consented && !a.IsUnavailable), a => Assert.NotEmpty(a.Sessions));
    }

    private static List<object> PlaySome(ReplayDataset dataset)
    {
        var playback = new PulsePlayback(dataset);
        var batches = new List<object> { PulseStream.Seek(playback, 1200) };
        PulseStream.SetSpeed(playback, 16);
        PulseStream.Play(playback);
        for (int tick = 0; tick < 10; tick++)
        {
            if (PulseStream.Tick(playback, PulseStream.TickS) is { } batch)
            {
                batches.Add(batch);
            }
        }
        return batches;
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
}
