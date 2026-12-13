using Redline.Domain;

namespace Redline.Infrastructure.Tracking;

/// <summary>Which team a tracked player belongs to.</summary>
public enum TeamSide
{
    Home,
    Away,
}

/// <summary>
/// Tracking in Redline's normalised format (brief §7.8): one importer per source converts to this, and everything
/// downstream (replay, live meters, post-session summary) only knows this format.
/// Coordinates are metres with the origin on the centre spot: x along the length of the pitch, y across it.
/// </summary>
/// <param name="Manifest">Match-level information: source, pitch, periods and players.</param>
/// <param name="Frames">Frames in time order. Frames with no player positions (broadcast cut-aways) are left out.</param>
public sealed record NormalisedTracking(TrackingManifest Manifest, IReadOnlyList<TrackingFrame> Frames);

/// <summary>Everything about a tracking dataset except the frames.</summary>
public sealed record TrackingManifest
{
    /// <summary>Version of this file format.</summary>
    public int FormatVersion { get; init; } = 1;
    /// <summary>Where the data came from.</summary>
    public required TrackingSource Source { get; init; }
    /// <summary>The source's own match id.</summary>
    public required string SourceMatchId { get; init; }
    /// <summary>What the source data is, e.g. "A-League 2024/25, broadcast tracking".</summary>
    public required string SourceDescription { get; init; }
    /// <summary>Attribution shown in the UI.</summary>
    public required string Credit { get; init; }
    /// <summary>Licence of the source data.</summary>
    public required string Licence { get; init; }
    /// <summary>Date the match was played, if known.</summary>
    public DateOnly? MatchDate { get; init; }
    /// <summary>Frames per second.</summary>
    public required double FrameRateHz { get; init; }
    /// <summary>Pitch length (m).</summary>
    public required double PitchLengthM { get; init; }
    /// <summary>Pitch width (m).</summary>
    public required double PitchWidthM { get; init; }
    /// <summary>Whether each position says if the player was detected or extrapolated (SkillCorner yes, Metrica no).</summary>
    public required bool HasDetectionFlags { get; init; }
    /// <summary>Display name of the home team (fictional once named).</summary>
    public required string HomeTeamName { get; init; }
    /// <summary>Display name of the away team (fictional once named).</summary>
    public required string AwayTeamName { get; init; }
    /// <summary>The periods of play.</summary>
    public required IReadOnlyList<TrackingPeriod> Periods { get; init; }
    /// <summary>Everyone who appears in the frames.</summary>
    public required IReadOnlyList<TrackedPlayer> Players { get; init; }
}

/// <summary>One period of play.</summary>
/// <param name="Period">1 or 2.</param>
/// <param name="StartFrame">First frame of the period.</param>
/// <param name="EndFrame">Last frame of the period.</param>
/// <param name="StartClockS">Match clock at the first frame (s): 0 for the first half, 2700 (45:00) for the second.</param>
public sealed record TrackingPeriod(int Period, int StartFrame, int EndFrame, double StartClockS);

/// <summary>A player in the dataset. Source player ids and real names are not kept.</summary>
/// <param name="ObjectId">Redline's id for the player in this dataset (1, 2, …). Object 0 is the ball.</param>
/// <param name="Team">Home or away.</param>
/// <param name="ShirtNumber">Shirt number shown on the pitch.</param>
/// <param name="Role">Role in the source line-up, e.g. "RCB" (may be empty).</param>
/// <param name="PositionGroup">Position group, e.g. "Central Defender" (may be "Unknown").</param>
/// <param name="DisplayName">Name shown in the UI (fictional).</param>
public sealed record TrackedPlayer(int ObjectId, TeamSide Team, int ShirtNumber, string Role, string PositionGroup, string DisplayName);

/// <summary>One frame.</summary>
/// <param name="Frame">Frame number (frames are 1 / FrameRateHz apart).</param>
/// <param name="Period">Period of play.</param>
/// <param name="Ball">Ball position, if known.</param>
/// <param name="Players">Positions of the players on the pitch.</param>
public sealed record TrackingFrame(int Frame, int Period, BallPosition? Ball, IReadOnlyList<PlayerPosition> Players);

/// <summary>A player's position in one frame.</summary>
/// <param name="ObjectId">The player's <see cref="TrackedPlayer.ObjectId"/>.</param>
/// <param name="XM">x (m).</param>
/// <param name="YM">y (m).</param>
/// <param name="IsDetected">False when the source extrapolated the position (the player was off camera).</param>
public readonly record struct PlayerPosition(int ObjectId, double XM, double YM, bool IsDetected);

/// <summary>The ball's position in one frame.</summary>
/// <param name="XM">x (m).</param>
/// <param name="YM">y (m).</param>
/// <param name="ZM">Height (m), if the source has it.</param>
/// <param name="IsDetected">False when the source extrapolated the position.</param>
public sealed record BallPosition(double XM, double YM, double? ZM, bool IsDetected);

/// <summary>Converts one source format into <see cref="NormalisedTracking"/> (brief §7.8: one interface, one importer per source).</summary>
public interface ITrackingImporter
{
    /// <summary>The source this importer reads.</summary>
    TrackingSource Source { get; }

    /// <summary>Reads the source files and returns normalised tracking.</summary>
    NormalisedTracking Import();
}
