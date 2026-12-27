namespace Redline.Api.Contracts;

/// <summary>A replay you can open in The Pulse.</summary>
/// <param name="SessionId">The replay session's id (the route is /pulse/{sessionId}).</param>
/// <param name="Title">"Replay: open tracking data (SkillCorner), player names fictional".</param>
/// <param name="Source">SkillCorner or Metrica.</param>
/// <param name="Date">When the source match was played.</param>
/// <param name="HomeTeam">Fictional home side.</param>
/// <param name="AwayTeam">Fictional away side.</param>
public sealed record PulseReplayDto(int SessionId, string Title, string Source, DateOnly Date, string HomeTeam, string AwayTeam);

/// <summary>Everything the Pulse page needs before frames start to stream.</summary>
/// <param name="Label">The label the brief requires on screen (§7.8).</param>
/// <param name="Credit">Attribution for the source data.</param>
/// <param name="HasDetectionFlags">Whether positions say detected vs extrapolated.</param>
/// <param name="FrameCount">Replay frames: both halves joined, half-time removed. Frame i is at i / FrameRateHz s.</param>
/// <param name="Coverage">Stretches of replay frames that have tracking; the rest are broadcast cut-aways.</param>
/// <param name="TrackedShare">Share of playing time with tracking (0–1).</param>
public sealed record PulseManifestDto(
    int SessionId,
    string Title,
    string Label,
    string Credit,
    string SourceDescription,
    bool HasDetectionFlags,
    double FrameRateHz,
    int FrameCount,
    double PitchLengthM,
    double PitchWidthM,
    string HomeTeam,
    string AwayTeam,
    IReadOnlyList<PulsePeriodDto> Periods,
    IReadOnlyList<PulsePlayerDto> Players,
    IReadOnlyList<PulseCoverageDto> Coverage,
    double TrackedShare,
    IReadOnlyList<PulseEventDto> Events,
    IReadOnlyList<PulseMomentDto> Moments,
    PulseThresholdsDto Thresholds);

/// <summary>A period in replay frames.</summary>
/// <param name="StartClockS">Match clock at the period's first frame (0 or 2700 s).</param>
public sealed record PulsePeriodDto(int Period, int StartIndex, int EndIndex, double StartClockS);

/// <summary>A player in the replay (fictional name).</summary>
/// <param name="Team">Home or Away.</param>
/// <param name="FirstIndex">First replay frame they appear in.</param>
/// <param name="LastIndex">Last replay frame they appear in.</param>
/// <param name="DetectedShare">Share of their positions the camera actually saw (0–1); the rest are extrapolated.</param>
public sealed record PulsePlayerDto(int ObjectId, string Team, int ShirtNumber, string Role, string DisplayName, int FirstIndex, int LastIndex, double DetectedShare);

/// <summary>A stretch of tracked replay frames (inclusive).</summary>
public sealed record PulseCoverageDto(int StartIndex, int EndIndex);

/// <summary>A place in the match to jump to.</summary>
/// <param name="Kind">"kick-off" or "second-half".</param>
public sealed record PulseEventDto(int Index, string Kind, string Label);

/// <summary>One of the match's biggest bursts, hardest stops or fastest sprints: each player's best of a kind, and only what the camera saw from start to end.</summary>
/// <param name="Kind">"Burst", "Stop" or "Sprint".</param>
/// <param name="PeakIndex">Replay frame where it was hardest.</param>
/// <param name="FromMs">Speed at the start (m/s).</param>
/// <param name="ToMs">Speed at the end (m/s); for a sprint its top speed over 1 s.</param>
/// <param name="DurationS">How long it lasted (s): for a burst or a stop, the time beyond ±3 m/s².</param>
/// <param name="X">Where on the pitch it was hardest (m from the centre spot).</param>
/// <param name="CurveReachS">SpeedCurveMs runs from this long before PeakIndex to this long after it.</param>
/// <param name="SpeedCurveMs">The player's speed at even steps; null where it isn't known.</param>
public sealed record PulseMomentDto(string Kind, int ObjectId, int StartIndex, int PeakIndex, int EndIndex, double ClockS, double FromMs, double ToMs, double DurationS, double DistanceM,
    double X, double Y, double CurveReachS, IReadOnlyList<double?> SpeedCurveMs);

/// <summary>The thresholds the meters use (from the squad's config), so the UI never hard-codes them.</summary>
/// <param name="DecisionLagS">How far HSR/sprint meters can trail the picture: an effort only counts once it has lasted its minimum duration.</param>
/// <param name="WalkMaxSpeedMs">Top of the walking zone; jogging goes from there to JogMaxSpeedMs, running from there to HsrThresholdMs.</param>
public sealed record PulseThresholdsDto(
    double WalkMaxSpeedMs,
    double JogMaxSpeedMs,
    double HsrThresholdMs,
    double SprintThresholdMs,
    double AccelThresholdMs2,
    double DecelThresholdMs2,
    double HsrMinDwellS,
    double SprintMinDwellS,
    double AccelMinDurationS,
    double SmoothingWindowS,
    double DecisionLagS);

/// <summary>The post-session summary computed by the backend over the whole replay (brief §4.3 AC).</summary>
public sealed record PulseSummaryDto(int SessionId, IReadOnlyList<PulsePlayerSummaryDto> Players);

/// <summary>One player's totals over tracked time.</summary>
/// <param name="PeakSpeedMs">Highest mean speed over 1 s of positions the camera saw; null when it never saw a full second.</param>
/// <param name="EstimatedDistanceM">Part of the distance from off-camera (extrapolated) positions.</param>
/// <param name="TrackedMinutes">Minutes the distance was measured over (cut-aways excluded).</param>
/// <param name="MetresPerTrackedMinute">Distance ÷ tracked minutes; null under one minute. Cut-aways are mostly stoppages, so this runs higher than a whole-match m/min.</param>
public sealed record PulsePlayerSummaryDto(
    int ObjectId,
    double DistanceM,
    double HsrDistanceM,
    double SprintDistanceM,
    int HsrEfforts,
    int SprintEfforts,
    int Accels,
    int Decels,
    double? PeakSpeedMs,
    double EstimatedDistanceM,
    double TrackedMinutes,
    double? MetresPerTrackedMinute,
    double DetectedShare,
    int RejectedSamples,
    double WalkDistanceM,
    double JogDistanceM);

/// <summary>
/// Where a player spent their tracked time, in square cells. Teams change ends at half-time, so second-half positions are
/// rotated 180° and the map faces the way the team played the first half.
/// </summary>
/// <param name="SecondsPerCell">Row-major from the bottom-left corner (−length/2, −width/2): Columns × Rows values.</param>
/// <param name="DetectedSeconds">Of the tracked time, how much the camera saw; the rest is extrapolated positions.</param>
public sealed record PulseHeatmapDto(int ObjectId, double CellSizeM, int Columns, int Rows, IReadOnlyList<double> SecondsPerCell, double TrackedSeconds, double DetectedSeconds);

// ---- SignalR (/hubs/pulse). Not in OpenAPI: the web app mirrors these in features/pulse/types.ts.

/// <summary>Returned by JoinSession.</summary>
public sealed record PulseJoinedDto(int SessionId, int FrameCount, double FrameRateHz);

/// <summary>What the server pushes ("frames") about ten times a second while playing, and once after a join or seek.</summary>
/// <param name="Index">Replay frame the batch ends on (the meters are for this frame).</param>
/// <param name="Reset">True after a join or seek: drop buffered frames and start from these.</param>
/// <param name="Meters">Everyone's running meters at <paramref name="Index"/>, or null when they aren't due: they are most of the message, and people read them a few times a second at most. Keep showing the last ones.</param>
/// <param name="Cutaway">Set when playback skipped a stretch without tracking (a broadcast replay or close-up).</param>
public sealed record PulseBatchDto(
    int Index,
    double ClockS,
    int Period,
    bool Playing,
    double Speed,
    bool Ended,
    bool Reset,
    IReadOnlyList<PulseFrameDto> Frames,
    IReadOnlyList<PulseMeterDto>? Meters,
    PulseCutawayDto? Cutaway);

/// <summary>
/// One frame, packed: B = [x, y, z, detected] for the ball (or null); P = [objectId, x, y, detected, speedMs, …] per player,
/// five numbers each. speedMs is the engine's smoothed speed (the one the meters use), or −1 when it is unknown.
/// </summary>
public sealed record PulseFrameDto(int I, double[]? B, double[] P);

/// <summary>A player's running meters at the batch's frame.</summary>
/// <param name="OnPitch">False before they come on and after they go off (their totals then stay frozen).</param>
/// <param name="Estimated">The current position is extrapolated (off camera), so the live values are estimates.</param>
/// <param name="SpeedMs">Current smoothed speed, or null when not tracked.</param>
/// <param name="PeakSpeedMs">Peak so far over camera-seen seconds; null until there is one.</param>
/// <param name="EstimatedDistanceM">Part of DistanceM from off-camera (extrapolated) positions.</param>
/// <param name="WalkDistanceM">Distance at up to 7.2 km/h. With JogDistanceM (to 14.4), HSR and sprint taken off the total, the rest is running.</param>
public sealed record PulseMeterDto(
    int ObjectId,
    bool OnPitch,
    bool Estimated,
    double DistanceM,
    double HsrDistanceM,
    double SprintDistanceM,
    int HsrEfforts,
    int SprintEfforts,
    int Accels,
    int Decels,
    double? SpeedMs,
    double? PeakSpeedMs,
    double EstimatedDistanceM,
    double WalkDistanceM,
    double JogDistanceM);

/// <summary>A skipped stretch without tracking.</summary>
public sealed record PulseCutawayDto(int FromIndex, int ToIndex, double Seconds);
