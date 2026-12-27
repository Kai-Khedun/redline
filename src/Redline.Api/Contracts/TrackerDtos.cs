namespace Redline.Api.Contracts;

/// <summary>One of the club's live trackers.</summary>
/// <param name="Player">Who wears it. Null when that player is no longer there: it then sends to nobody.</param>
/// <param name="Consented">The player agreed to live tracking. Without it nothing the tracker sends is shown.</param>
/// <param name="HeardUtc">When it last sent something since the server started.</param>
public sealed record TrackerDto(int Id, string Name, int? AthleteId, string? Player, bool Consented, DateTime? HeardUtc);

public sealed record NewTrackerDto(string? Name, int AthleteId);

/// <param name="Key">Shown this once. Only its fingerprint is stored, so it can't be looked up again.</param>
/// <param name="Path">Where the tracker sends its batches.</param>
public sealed record TrackerKeyDto(TrackerDto Tracker, string Key, string Path);

/// <summary>What a tracker sends, about once a second. The key goes in the X-Tracker-Key header.</summary>
/// <param name="Fixes">Positions since the last batch, oldest first.</param>
public sealed record TrackerBatchDto(IReadOnlyList<TrackerFixDto> Fixes);

/// <param name="T">Milliseconds since 1970, by the satellites' clock.</param>
/// <param name="Lat">Latitude (°).</param>
/// <param name="Lon">Longitude (°).</param>
/// <param name="Acc">The tracker's own estimate of its error (m).</param>
public sealed record TrackerFixDto(double T, double Lat, double Lon, double Acc);

/// <param name="Shown">False: the positions were thrown away, and <paramref name="Why"/> says why.</param>
public sealed record TrackerAnswerDto(bool Shown, string? Why);
