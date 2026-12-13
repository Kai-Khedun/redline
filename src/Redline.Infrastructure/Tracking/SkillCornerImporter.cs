using System.Globalization;
using System.Text.Json;
using Redline.Domain;

namespace Redline.Infrastructure.Tracking;

/// <summary>
/// Imports SkillCorner open data (github.com/SkillCorner/opendata, MIT licence): <c>{id}_match.json</c> for the line-ups
/// and pitch, and <c>{id}_tracking_extrapolated.jsonl</c> with one JSON object per frame at 10 fps. Broadcast tracking
/// only sees what the camera sees: off-camera players are extrapolated (<c>is_detected = false</c>), and during replays
/// and close-ups the frame has no players at all. Those frames are left out, so they show up as gaps.
/// Real player ids and names are not copied: players become numbered objects that the seeder gives fictional names.
/// </summary>
/// <param name="matchJsonPath">Path to <c>{id}_match.json</c>.</param>
/// <param name="trackingJsonlPath">Path to <c>{id}_tracking_extrapolated.jsonl</c>.</param>
public sealed class SkillCornerImporter(string matchJsonPath, string trackingJsonlPath) : ITrackingImporter
{
    /// <summary>SkillCorner broadcast tracking is published at 10 frames per second.</summary>
    public const double FrameRateHz = 10;

    /// <inheritdoc />
    public TrackingSource Source => TrackingSource.SkillCorner;

    /// <inheritdoc />
    public NormalisedTracking Import()
    {
        using var match = JsonDocument.Parse(File.ReadAllText(matchJsonPath));
        var root = match.RootElement;
        int homeTeamId = root.GetProperty("home_team").GetProperty("id").GetInt32();

        // Only players who were on the pitch at some point get an object id: home first, then away, in kick-off order.
        var onPitch = root.GetProperty("players").EnumerateArray()
            .Where(p => p.TryGetProperty("playing_time", out var played) && played.ValueKind == JsonValueKind.Object
                && played.TryGetProperty("total", out var total) && total.ValueKind == JsonValueKind.Object)
            .Select(p => new
            {
                SourceId = p.GetProperty("id").GetInt64(),
                Team = p.GetProperty("team_id").GetInt32() == homeTeamId ? TeamSide.Home : TeamSide.Away,
                Number = p.GetProperty("number").GetInt32(),
                Role = Text(p.GetProperty("player_role"), "acronym"),
                Group = Text(p.GetProperty("player_role"), "position_group"),
                FirstFrame = p.GetProperty("playing_time").GetProperty("total").GetProperty("start_frame").GetInt32(),
            })
            .OrderBy(p => p.Team).ThenBy(p => p.FirstFrame).ThenBy(p => p.Number)
            .ToList();
        var objectIds = new Dictionary<long, int>();
        var players = new List<TrackedPlayer>();
        foreach (var p in onPitch)
        {
            int objectId = players.Count + 1;
            objectIds[p.SourceId] = objectId;
            players.Add(new TrackedPlayer(objectId, p.Team, p.Number, p.Role, p.Group, $"{p.Team} #{p.Number}"));
        }

        var frames = new List<TrackingFrame>();
        var periodStartClock = new Dictionary<int, double>();
        foreach (string line in File.ReadLines(trackingJsonlPath))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }
            using var doc = JsonDocument.Parse(line);
            var f = doc.RootElement;
            if (f.GetProperty("period").ValueKind != JsonValueKind.Number)
            {
                continue; // before kick-off, half-time and after the final whistle
            }
            int period = f.GetProperty("period").GetInt32();
            if (!periodStartClock.ContainsKey(period) && f.GetProperty("timestamp").GetString() is { } stamp)
            {
                periodStartClock[period] = ClockSeconds(stamp);
            }
            var positions = new List<PlayerPosition>();
            foreach (var p in f.GetProperty("player_data").EnumerateArray())
            {
                if (objectIds.TryGetValue(p.GetProperty("player_id").GetInt64(), out int objectId)
                    && Number(p, "x") is { } x && Number(p, "y") is { } y)
                {
                    positions.Add(new PlayerPosition(objectId, x, y, p.GetProperty("is_detected").ValueKind == JsonValueKind.True));
                }
            }
            if (positions.Count == 0)
            {
                continue; // broadcast cut-away: no tracking in this frame
            }
            var b = f.GetProperty("ball_data");
            BallPosition? ball = Number(b, "x") is { } bx && Number(b, "y") is { } by
                ? new BallPosition(bx, by, Number(b, "z"), b.GetProperty("is_detected").ValueKind == JsonValueKind.True)
                : null;
            frames.Add(new TrackingFrame(f.GetProperty("frame").GetInt32(), period, ball, positions));
        }

        var periods = root.GetProperty("match_periods").EnumerateArray()
            .Select(p => new TrackingPeriod(
                p.GetProperty("period").GetInt32(),
                p.GetProperty("start_frame").GetInt32(),
                p.GetProperty("end_frame").GetInt32(),
                periodStartClock.GetValueOrDefault(p.GetProperty("period").GetInt32())))
            .ToList();

        string matchId = root.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture);
        string competition = root.TryGetProperty("competition_edition", out var edition) && edition.ValueKind == JsonValueKind.Object
            ? Text(edition, "name") : "League match";
        var manifest = new TrackingManifest
        {
            Source = TrackingSource.SkillCorner,
            SourceMatchId = matchId,
            SourceDescription = $"{competition}, match {matchId}: broadcast tracking at 10 fps",
            Credit = "Tracking data: SkillCorner open data (github.com/SkillCorner/opendata), MIT licence.",
            Licence = "MIT",
            MatchDate = root.GetProperty("date_time").GetString() is { } when
                ? DateOnly.FromDateTime(DateTime.Parse(when, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal))
                : null,
            FrameRateHz = FrameRateHz,
            PitchLengthM = root.GetProperty("pitch_length").GetDouble(),
            PitchWidthM = root.GetProperty("pitch_width").GetDouble(),
            HasDetectionFlags = true,
            HomeTeamName = "Home",
            AwayTeamName = "Away",
            Periods = periods,
            Players = players,
        };
        return new NormalisedTracking(manifest, frames);
    }

    /// <summary>"01:23:12.30" → 4992.3 s.</summary>
    internal static double ClockSeconds(string stamp)
    {
        var parts = stamp.Split(':');
        return int.Parse(parts[0], CultureInfo.InvariantCulture) * 3600
            + int.Parse(parts[1], CultureInfo.InvariantCulture) * 60
            + double.Parse(parts[2], CultureInfo.InvariantCulture);
    }

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
}
