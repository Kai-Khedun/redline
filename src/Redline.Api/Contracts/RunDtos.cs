namespace Redline.Api.Contracts;

/// <summary>A run file as text (GPX, TCX or CSV).</summary>
public sealed record RunUploadDto(string FileName, string Content, string? Name);

/// <summary>A run, ready to replay. Positions are metres from where it started, never a place on Earth.</summary>
/// <param name="Id">Set for a saved run; null for a preview, which is never stored.</param>
/// <param name="FastestKmh">Mean speed of the fastest 5 seconds.</param>
/// <param name="FastestStartS">When those 5 seconds start on the path's clock.</param>
/// <param name="SprintsReliable">False for phones and watches (about one position a second): no sprint numbers are given.</param>
/// <param name="HsrM">High-speed running, only when the recording is fast enough to trust.</param>
/// <param name="Sprints">Sprint efforts, only when the recording is fast enough to trust.</param>
/// <param name="Note">What this recording can and can't tell you, in plain words.</param>
public sealed record RunDto(int? Id, string Name, string Source, DateOnly? RecordedOn, double DurationS, double MovingS, double DistanceM, double? FastestKmh,
    double? FastestStartS, double SampleRateHz, double? AccuracyM, bool SprintsReliable, double? HsrM, int? Sprints, int DroppedFixes, string Note, RunPathDto Path, RunZonesDto? Zones = null);

/// <summary>A run's distance by speed (m). Null on runs kept before Redline measured it.</summary>
/// <param name="FastM">Everything above high-speed running.</param>
public sealed record RunZonesDto(double WalkM, double JogM, double RunM, double FastM, double WalkMaxKmh, double JogMaxKmh, double RunMaxKmh);

/// <summary>The path as parallel lists, one entry per point.</summary>
/// <param name="T">Seconds since the start.</param>
/// <param name="X">Metres east of the start.</param>
/// <param name="Y">Metres north of the start.</param>
/// <param name="Kmh">Speed.</param>
/// <param name="Breaks">Indexes that start again after a pause.</param>
public sealed record RunPathDto(IReadOnlyList<double> T, IReadOnlyList<double> X, IReadOnlyList<double> Y, IReadOnlyList<double> Kmh, IReadOnlyList<int> Breaks);

/// <summary>A saved run in the athlete's list.</summary>
public sealed record RunSummaryDto(int Id, string Name, DateOnly? RecordedOn, double DistanceM, double DurationS);

/// <summary>A live session: the code phones join with.</summary>
public sealed record LiveSessionDto(string Code, DateTime ExpiresUtc);

/// <summary>Turns something of a live session on or off.</summary>
public sealed record LiveSwitchDto(bool On);

/// <summary>What a phone sees before it joins.</summary>
public sealed record LiveInviteDto(string Code, string ClubName);

/// <summary>A runner on the big screen. Metres from the session's centre; the real location never leaves the server.</summary>
/// <param name="Colour">0–7, a colour from the screen's list.</param>
/// <param name="AccuracyM">How far off the phone thinks it may be: drawn as the ring around the dot.</param>
/// <param name="Kmh">Speed over the last few seconds; null until there is enough to say.</param>
/// <param name="IsTest">A simulated runner, labelled as such on screen.</param>
/// <param name="SignalLost">The connection dropped. The dot stays where it last was, for a short while, in case it comes back.</param>
/// <param name="Number">The number to draw on the dot. Only the club's vests and trackers have one: a phone shows the name typed into it.</param>
public sealed record LiveRunnerDto(int Id, string Name, int Colour, double X, double Y, double? AccuracyM, double? Kmh, double DistanceM, double? FastestKmh, double ElapsedS, bool IsTest, bool SignalLost, int? Number);

/// <summary>What a phone gets when it joins.</summary>
/// <param name="ResumeKey">Only this phone knows it. With it the phone can carry on as the same runner after its connection drops.</param>
public sealed record LiveJoinedDto(LiveRunnerDto Runner, string ResumeKey);

/// <summary>One position from a phone.</summary>
/// <param name="TimeMs">When the phone measured it, by its own clock (ms).</param>
public sealed record PhoneFixDto(double Latitude, double Longitude, double AccuracyM, double TimeMs);
