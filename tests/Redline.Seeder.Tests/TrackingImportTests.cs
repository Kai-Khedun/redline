using System.Text.Json;
using Redline.Domain;
using Redline.Infrastructure.Tracking;
using Redline.Seeder.Tracking;

namespace Redline.Seeder.Tests;

/// <summary>Importers on tiny hand-made files in each source's format, plus the normalised file round trip.</summary>
public sealed class TrackingImportTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("redline-tracking-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string File(string name, string content)
    {
        string path = Path.Combine(_dir, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    /// <summary>A SkillCorner-shaped match: 2 home and 2 away players on the pitch, one unused substitute.</summary>
    private NormalisedTracking SkillCornerFixture()
    {
        string match = File("match.json", """
        {
          "id": 99, "date_time": "2025-05-17T09:35:00Z", "pitch_length": 105, "pitch_width": 68,
          "competition_edition": { "name": "Test League" },
          "home_team": { "id": 1, "name": "Real Home FC" }, "away_team": { "id": 2, "name": "Real Away FC" },
          "match_periods": [ { "period": 1, "start_frame": 10, "end_frame": 12 }, { "period": 2, "start_frame": 20, "end_frame": 21 } ],
          "players": [
            { "id": 501, "team_id": 1, "number": 25, "first_name": "Real", "last_name": "Keeper", "player_role": { "acronym": "GK", "position_group": "Other" }, "playing_time": { "total": { "start_frame": 10 } } },
            { "id": 502, "team_id": 1, "number": 7, "first_name": "Real", "last_name": "Winger", "player_role": { "acronym": "RW", "position_group": "Wide Attacker" }, "playing_time": { "total": { "start_frame": 10 } } },
            { "id": 503, "team_id": 1, "number": 40, "first_name": "Unused", "last_name": "Sub", "player_role": { "acronym": "SUB", "position_group": "Other" }, "playing_time": { "total": null } },
            { "id": 601, "team_id": 2, "number": 10, "player_role": { "acronym": "CF", "position_group": "Center Forward" }, "playing_time": { "total": { "start_frame": 10 } } },
            { "id": 602, "team_id": 2, "number": 4, "player_role": { "acronym": "LCB", "position_group": "Central Defender" }, "playing_time": { "total": { "start_frame": 10 } } }
          ]
        }
        """);
        string tracking = File("tracking.jsonl", string.Join("\n",
            """{"frame": 0, "timestamp": null, "period": null, "ball_data": {"x": null, "y": null, "z": null, "is_detected": null}, "player_data": []}""",
            """{"frame": 10, "timestamp": "00:00:00.00", "period": 1, "ball_data": {"x": 0.5, "y": -0.25, "z": 0.1, "is_detected": true}, "player_data": [{"x": -50.0, "y": 1.0, "player_id": 501, "is_detected": false}, {"x": 10.0, "y": 20.0, "player_id": 502, "is_detected": true}, {"x": 1.0, "y": 2.0, "player_id": 601, "is_detected": true}, {"x": 3.0, "y": 4.0, "player_id": 602, "is_detected": true}]}""",
            """{"frame": 11, "timestamp": "00:00:00.10", "period": 1, "ball_data": {"x": null, "y": null, "z": null, "is_detected": null}, "player_data": []}""",
            """{"frame": 12, "timestamp": "00:00:00.20", "period": 1, "ball_data": {"x": null, "y": null, "z": null, "is_detected": null}, "player_data": [{"x": 10.5, "y": 20.0, "player_id": 502, "is_detected": true}, {"x": 0.0, "y": 0.0, "player_id": 999, "is_detected": true}]}""",
            """{"frame": 20, "timestamp": "00:45:00.00", "period": 2, "ball_data": {"x": 0.0, "y": 0.0, "z": null, "is_detected": false}, "player_data": [{"x": 50.0, "y": -1.0, "player_id": 501, "is_detected": true}]}""",
            ""));
        return new SkillCornerImporter(match, tracking).Import();
    }

    [Fact]
    public void SkillCorner_frames_are_normalised_and_cut_aways_left_out()
    {
        var t = SkillCornerFixture();

        // Pre-match frame 0 and the empty cut-away frame 11 are dropped; frame 12's unknown player is ignored.
        Assert.Equal([10, 12, 20], t.Frames.Select(f => f.Frame));
        Assert.Equal(4, t.Manifest.Players.Count);                                  // the unused substitute is left out
        Assert.Equal([TeamSide.Home, TeamSide.Home, TeamSide.Away, TeamSide.Away], t.Manifest.Players.Select(p => p.Team));
        // Object ids: home first, by kick-off frame then shirt number (#7 = 1, #25 = 2), then away.
        Assert.Equal([7, 25, 4, 10], t.Manifest.Players.Select(p => p.ShirtNumber));
        var keeper = t.Frames[0].Players.Single(p => p.ObjectId == 2);
        Assert.Equal((-50.0, 1.0, false), (keeper.XM, keeper.YM, keeper.IsDetected)); // extrapolated stays flagged
        Assert.Equal(new BallPosition(0.5, -0.25, 0.1, true), t.Frames[0].Ball);
        Assert.Null(t.Frames[1].Ball);
        Assert.Single(t.Frames[1].Players);

        Assert.Equal(10, t.Manifest.FrameRateHz);
        Assert.True(t.Manifest.HasDetectionFlags);
        Assert.Equal(new DateOnly(2025, 5, 17), t.Manifest.MatchDate);
        Assert.Equal(2700, t.Manifest.Periods.Single(p => p.Period == 2).StartClockS); // second half starts at 45:00
        Assert.Contains("MIT", t.Manifest.Credit);
    }

    [Fact]
    public void Real_names_and_ids_are_not_kept_and_fictional_names_respect_positions()
    {
        var named = FictionalNames.Apply(SkillCornerFixture());
        string manifest = JsonSerializer.Serialize(named.Manifest);

        Assert.DoesNotContain("Real", manifest);   // real names and team names
        Assert.DoesNotContain("501", manifest);    // source player ids
        Assert.Equal("Durban Breakers FC", named.Manifest.HomeTeamName);
        Assert.Equal(FictionalNames.AwayTeamName, named.Manifest.AwayTeamName);
        var home = named.Manifest.Players.Where(p => p.Team == TeamSide.Home).ToList();
        Assert.Equal("Lunga Cele", home[0].DisplayName);                  // first-choice winger
        Assert.Equal("Ayanda Dlamini", home[1].DisplayName);              // the goalkeeper gets a goalkeeper's name
        Assert.Equal(1, home[1].ShirtNumber);                              // ... and that player's shirt number
        Assert.Equal("Kestrels #10", named.Manifest.Players.Single(p => p.Team == TeamSide.Away && p.ShirtNumber == 10).DisplayName);
    }

    [Fact]
    public void Metrica_csv_is_converted_from_0_1_to_metres_from_the_centre()
    {
        const string header = ",,,Home,,Home,,,\n,,,11,,1,,,\nPeriod,Frame,Time [s],Player11,,Player1,,Ball,\n";
        string home = File("home.csv", header +
            "1,1,0.04,0.75,0.25,0.5,0.5,0.5,0.5\n" +
            "1,2,0.08,NaN,NaN,0.5,0.5,NaN,NaN\n" +
            "2,3,0.12,0.25,0.75,0.5,0.5,0.6,0.4\n");
        string away = File("away.csv", ",,,Away,,,\n,,,25,,,\nPeriod,Frame,Time [s],Player25,,Ball,\n" +
            "1,1,0.04,0.1,0.9,0.5,0.5\n" +
            "1,2,0.08,0.1,0.9,NaN,NaN\n" +
            "2,3,0.12,NaN,NaN,0.6,0.4\n");
        var t = new MetricaImporter(home, away).Import();

        // x: (0.75 − 0.5) × 105 = 26.25 m; y: (0.5 − 0.25) × 68 = +17 m (Metrica's y points down, ours up).
        var p11 = t.Frames[0].Players.Single(p => p.ObjectId == 1);
        Assert.Equal(26.25, p11.XM, 9);
        Assert.Equal(17, p11.YM, 9);
        Assert.Equal(3, t.Manifest.Players.Count);                // 2 home + 1 away
        Assert.Equal(25, t.Manifest.Players[2].ShirtNumber);
        Assert.Equal(2, t.Frames[1].Players.Count);               // Player11 missing in frame 2
        Assert.Null(t.Frames[1].Ball);
        Assert.Equal(25, t.Manifest.FrameRateHz);
        Assert.False(t.Manifest.HasDetectionFlags);
        Assert.Equal([1, 2], t.Manifest.Periods.Select(p => p.Period));
        Assert.All(t.Frames.SelectMany(f => f.Players), p => Assert.True(p.IsDetected));
    }

    [Fact]
    public void The_normalised_files_round_trip()
    {
        var original = FictionalNames.Apply(SkillCornerFixture());
        string folder = Path.Combine(_dir, "dataset");
        TrackingStore.Write(folder, original);
        var copy = TrackingStore.Read(folder);

        Assert.Equal(original.Manifest.Players, copy.Manifest.Players);
        Assert.Equal(original.Manifest.Periods, copy.Manifest.Periods);
        Assert.Equal(original.Frames.Select(f => f.Frame), copy.Frames.Select(f => f.Frame));
        Assert.Equal(original.Frames[0].Players, copy.Frames[0].Players);
        Assert.Equal(original.Frames[0].Ball, copy.Frames[0].Ball);
        Assert.Equal(original.Frames[2].Ball, copy.Frames[2].Ball);   // z missing stays missing
        Assert.Equal([folder], TrackingPaths.Datasets(_dir));
        Assert.Equal(_dir, TrackingPaths.Resolve(_dir, "."));
        Assert.Null(TrackingPaths.Resolve(Path.Combine(_dir, "missing"), "."));
    }
}
