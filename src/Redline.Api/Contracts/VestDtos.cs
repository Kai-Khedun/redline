namespace Redline.Api.Contracts;

/// <summary>Everything the vest import screen needs before a file is chosen.</summary>
/// <param name="Today">The last day with data: a session can't be later.</param>
public sealed record VestDeskDto(DateOnly Today, IReadOnlyList<VestSessionDto> Sessions, IReadOnlyList<VestPlayerDto> Players, IReadOnlyList<VestImportDto> Imports);

/// <param name="HasNumbers">Players who already have GPS numbers for this session.</param>
/// <param name="HasMinutes">Players whose minutes in this session are already known.</param>
public sealed record VestSessionDto(int Id, DateOnly Date, string Title, string Type, IReadOnlyList<int> HasNumbers, IReadOnlyList<int> HasMinutes);

/// <param name="Consented">Agreed to GPS and performance data. Without it their recording can't be imported.</param>
/// <param name="AgreedToLive">Agreed on a text that explains live trackers.</param>
/// <param name="TestedTopKmh">Their tested top speed, to spot a vest that was worn by somebody else.</param>
public sealed record VestPlayerDto(int Id, string Name, int ShirtNumber, bool Consented, bool AgreedToLive, string? Vest, double? TestedTopKmh);

/// <summary>An import that can still be undone.</summary>
public sealed record VestImportDto(int Id, DateOnly SessionDate, string SessionTitle, int Players, string ImportedBy, DateTime ImportedUtc);

/// <summary>One player's recording, read and waiting to be saved. The positions themselves are already gone.</summary>
/// <param name="Id">Names the recording when saving. Empty when it can't be used.</param>
/// <param name="Vest">The vest's number in the file.</param>
/// <param name="NameInFile">The player's name in the vest system.</param>
/// <param name="StartedUtc">When it began, if the file says so without doubt.</param>
/// <param name="AthleteId">Whose it is, if Redline can tell.</param>
/// <param name="MatchedBy">Vest or Name; null when nobody matched.</param>
/// <param name="Totals">Null when the recording can't be used (<paramref name="Problem"/> says why), or while nobody has said whose it is.</param>
/// <param name="Simulated">The file says it came from pretend vests.</param>
public sealed record VestRowDto(string Id, string FileName, string? Vest, string? NameInFile, DateTime? StartedUtc, int? AthleteId, string? MatchedBy, VestTotalsDto? Totals, string? Problem, bool Simulated);

/// <param name="Minutes">Without breaks of more than five minutes.</param>
/// <param name="BreakMin">Those breaks: half-time, or a signal lost for that long.</param>
/// <param name="HsrM">High-speed running, sprints not included.</param>
/// <param name="Quality">Good, Fair or Poor.</param>
/// <param name="LostPct">Share of the session's readings that are missing.</param>
public sealed record VestTotalsDto(int Minutes, int BreakMin, int DistanceM, int HsrM, int SprintM, int Sprints, double TopSpeedKmh, int Accels, int Decels, double SampleRateHz, string Quality, double LostPct);

/// <param name="SessionId">An existing session, or null to make <paramref name="NewSession"/>.</param>
/// <param name="RememberVests">Pair each vest number with its player, so the next file matches by itself.</param>
public sealed record VestSaveDto(int? SessionId, VestNewSessionDto? NewSession, IReadOnlyList<VestChoiceDto> Rows, bool RememberVests);

/// <param name="Type">Training, Match or Recovery.</param>
public sealed record VestNewSessionDto(DateOnly Date, string Type);

/// <param name="Minutes">Minutes played or trained, as staff say: a substitute wears the vest much longer than they play. Not needed when the session already has them.</param>
public sealed record VestChoiceDto(string Id, int AthleteId, int? Minutes = null);

public sealed record VestSavedDto(int ImportId, int Players, DateOnly SessionDate, string SessionTitle);
