namespace Redline.Api.Contracts;

/// <summary>A roster file to check (DryRun) or import.</summary>
/// <param name="Csv">The file's text, first row = headers.</param>
/// <param name="Mapping">Optional field → header choices from the preview (fields: FirstName, LastName, DateOfBirth, Position, ShirtNumber, DominantFoot, HeightCm, MassKg).</param>
/// <param name="DryRun">True: only check and report. False: import, but only if every row is clean.</param>
public sealed record RosterImportRequestDto(string Csv, IReadOnlyDictionary<string, string>? Mapping, bool DryRun);

/// <summary>What the import found: the column used for each field, every row with its problems, and the totals.</summary>
/// <param name="Mapping">Field → header used (null: no column).</param>
/// <param name="FileErrors">Problems with the whole file (missing columns, too large, empty).</param>
/// <param name="Imported">True when the athletes were added.</param>
public sealed record RosterImportReportDto(IReadOnlyList<string> Headers, IReadOnlyDictionary<string, string?> Mapping, IReadOnlyList<RosterFieldDto> Fields,
    IReadOnlyList<RosterRowDto> Rows, int Ready, int WithErrors, int AlreadyInSquad, bool Imported, IReadOnlyList<string> FileErrors);

/// <summary>A field the import understands.</summary>
public sealed record RosterFieldDto(string Key, string Label, bool Required);

/// <summary>One row: its values per field, its problems, and its status (Ready, Error, AlreadyInSquad, Imported).</summary>
public sealed record RosterRowDto(int Row, IReadOnlyDictionary<string, string> Values, IReadOnlyList<RosterIssueDto> Issues, string Status);

/// <summary>One problem on a row.</summary>
public sealed record RosterIssueDto(string? Field, string Message);

/// <summary>Every threshold, grouped, with its default (brief §4.5 staff step 3).</summary>
/// <param name="CanEdit">The Head of Performance configures thresholds.</param>
public sealed record ThresholdsDto(IReadOnlyList<ThresholdGroupDto> Groups, bool CanEdit);

/// <summary>A group of thresholds (speed zones, load, wellness, …).</summary>
public sealed record ThresholdGroupDto(string Key, string Title, IReadOnlyList<ThresholdDto> Items);

/// <summary>One threshold.</summary>
/// <param name="IsWhole">A count or a number of days: whole numbers only.</param>
/// <param name="Applied">False when nothing in this demo uses it yet (shown, but marked).</param>
/// <param name="Scope">Where a change takes effect, when that isn't everywhere.</param>
public sealed record ThresholdDto(string Key, string Description, double Value, double Default, bool IsWhole, bool Applied, string? Scope);

/// <summary>New values by key. A value equal to the default removes the squad's override.</summary>
public sealed record ThresholdUpdateDto(IReadOnlyDictionary<string, double> Values);
