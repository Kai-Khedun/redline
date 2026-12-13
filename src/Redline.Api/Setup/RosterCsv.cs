using System.Globalization;
using System.Text;
using Redline.Api.Onboarding;
using Redline.Domain;

namespace Redline.Api.Setup;

/// <summary>A roster field the import understands.</summary>
public enum RosterField { FirstName, LastName, DateOfBirth, Position, ShirtNumber, DominantFoot, HeightCm, MassKg }

/// <summary>One problem with one field of one row.</summary>
public sealed record RosterIssue(RosterField? Field, string Message);

/// <summary>A parsed, validated roster row. <see cref="Athlete"/> is set when the row can be imported.</summary>
public sealed record RosterRow(int RowNumber, IReadOnlyDictionary<RosterField, string> Values, IReadOnlyList<RosterIssue> Issues, Athlete? Athlete, bool AlreadyInSquad);

/// <summary>The whole file: headers, the column used for each field, every row, and file-level problems.</summary>
public sealed record RosterParse(IReadOnlyList<string> Headers, IReadOnlyDictionary<RosterField, string?> Mapping, IReadOnlyList<RosterRow> Rows, IReadOnlyList<string> FileErrors);

/// <summary>
/// Roster CSV import (brief §4.5 staff step 2): reads a header row, maps columns to fields (by common header names, or a
/// mapping the user chose), and validates every row against the same rules as onboarding. Nothing is guessed: a value
/// that can't be read is an error on that row, shown inline, and the file is imported only when every row is clean.
/// </summary>
public static class RosterCsv
{
    /// <summary>Largest file accepted (rows after the header).</summary>
    public const int MaxRows = 200;

    /// <summary>Largest file accepted (characters).</summary>
    public const int MaxChars = 100_000;

    /// <summary>Fields every row needs (height and body mass too: the athlete record can't be stored without them).</summary>
    public static readonly IReadOnlySet<RosterField> Required = new HashSet<RosterField>
    {
        RosterField.FirstName, RosterField.LastName, RosterField.DateOfBirth, RosterField.Position, RosterField.ShirtNumber,
        RosterField.HeightCm, RosterField.MassKg,
    };

    /// <summary>Longest first or last name stored.</summary>
    public const int MaxNameLength = 64;

    /// <summary>Header names recognised for each field (compared lower-case, without spaces, dots, dashes or underscores).</summary>
    private static readonly Dictionary<RosterField, string[]> Aliases = new()
    {
        [RosterField.FirstName] = ["firstname", "first", "givenname", "name"],
        [RosterField.LastName] = ["lastname", "surname", "last", "familyname"],
        [RosterField.DateOfBirth] = ["dateofbirth", "dob", "birthdate", "born"],
        [RosterField.Position] = ["position", "pos", "role"],
        [RosterField.ShirtNumber] = ["shirtnumber", "shirt", "number", "no", "#", "squadnumber", "jersey"],
        [RosterField.DominantFoot] = ["dominantfoot", "foot", "preferredfoot"],
        [RosterField.HeightCm] = ["heightcm", "height"],
        [RosterField.MassKg] = ["masskg", "mass", "weightkg", "weight"],
    };

    /// <summary>Position words → the position group and the label shown (the label keeps detail such as LB or CDM).</summary>
    private static readonly Dictionary<string, (Position Position, string Label)> Positions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GK"] = (Position.GK, "GK"), ["Goalkeeper"] = (Position.GK, "GK"),
        ["CB"] = (Position.CB, "CB"), ["Centre-back"] = (Position.CB, "CB"), ["Center-back"] = (Position.CB, "CB"), ["Centre back"] = (Position.CB, "CB"),
        ["FB"] = (Position.FB, "FB"), ["Full-back"] = (Position.FB, "FB"), ["Fullback"] = (Position.FB, "FB"), ["LB"] = (Position.FB, "LB"), ["RB"] = (Position.FB, "RB"),
        ["LWB"] = (Position.FB, "LWB"), ["RWB"] = (Position.FB, "RWB"),
        ["CM"] = (Position.CM, "CM"), ["Midfielder"] = (Position.CM, "CM"), ["CDM"] = (Position.CM, "CDM"), ["DM"] = (Position.CM, "CDM"), ["CAM"] = (Position.CM, "CAM"),
        ["W"] = (Position.W, "W"), ["Winger"] = (Position.W, "W"), ["LW"] = (Position.W, "LW"), ["RW"] = (Position.W, "RW"), ["LM"] = (Position.W, "LM"), ["RM"] = (Position.W, "RM"),
        ["FW"] = (Position.FW, "ST"), ["ST"] = (Position.FW, "ST"), ["CF"] = (Position.FW, "CF"), ["Forward"] = (Position.FW, "ST"), ["Striker"] = (Position.FW, "ST"),
    };

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy"];

    /// <summary>
    /// Parses and validates a roster file.
    /// </summary>
    /// <param name="csv">The file's text (comma- or semicolon-separated, first row = headers).</param>
    /// <param name="chosenMapping">Optional field → header choices from the preview; unrecognised fields are auto-mapped.</param>
    /// <param name="squad">The athletes already in the squad (shirt numbers and duplicates).</param>
    /// <param name="squadId">Squad the new athletes join.</param>
    /// <param name="today">The demo's today (age and join date).</param>
    public static RosterParse Parse(string csv, IReadOnlyDictionary<string, string>? chosenMapping, IReadOnlyList<Athlete> squad, int squadId, DateOnly today)
    {
        if (csv.Length > MaxChars)
        {
            return Fail($"The file is too large: at most {MaxChars:N0} characters.");
        }
        var lines = Records(csv.TrimStart('﻿'));
        if (lines.Count == 0)
        {
            return Fail("The file is empty.");
        }
        var headers = lines[0].Select(h => h.Trim()).ToList();
        if (lines.Count - 1 > MaxRows)
        {
            return Fail($"At most {MaxRows} athletes per file.");
        }

        var mapping = Map(headers, chosenMapping);
        var fileErrors = Required.Where(f => mapping[f] is null).Select(f => $"No column for {Label(f)}: pick one in the mapping.").ToList();
        if (fileErrors.Count > 0)
        {
            return new RosterParse(headers, mapping, [], fileErrors);
        }

        var takenShirts = squad.ToDictionary(a => a.ShirtNumber, a => a.FullName);
        var shirtsInFile = new Dictionary<int, int>();
        var rows = new List<RosterRow>();
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].All(string.IsNullOrWhiteSpace))
            {
                continue;
            }
            var values = mapping.Where(m => m.Value is not null)
                .ToDictionary(m => m.Key, m => Cell(lines[i], headers.IndexOf(m.Value!)));
            rows.Add(Validate(i + 1, values, squad, takenShirts, shirtsInFile, squadId, today));
        }
        if (rows.Count == 0)
        {
            fileErrors.Add("No athletes in the file: only a header row.");
        }
        return new RosterParse(headers, mapping, rows, fileErrors);

        RosterParse Fail(string message) => new([], Enum.GetValues<RosterField>().ToDictionary(f => f, _ => (string?)null), [], [message]);
    }

    /// <summary>A field's name as staff read it.</summary>
    public static string Label(RosterField field) => field switch
    {
        RosterField.FirstName => "first name",
        RosterField.LastName => "last name",
        RosterField.DateOfBirth => "date of birth",
        RosterField.ShirtNumber => "shirt number",
        RosterField.DominantFoot => "dominant foot",
        RosterField.HeightCm => "height (cm)",
        RosterField.MassKg => "body mass (kg)",
        _ => "position",
    };

    private static RosterRow Validate(int rowNumber, Dictionary<RosterField, string> values, IReadOnlyList<Athlete> squad,
        Dictionary<int, string> takenShirts, Dictionary<int, int> shirtsInFile, int squadId, DateOnly today)
    {
        var issues = new List<RosterIssue>();
        string Get(RosterField f) => values.GetValueOrDefault(f, "").Trim();
        string first = Get(RosterField.FirstName), last = Get(RosterField.LastName);

        // The same person already in the squad (name and date of birth): skipped, not an error, so re-importing is safe.
        if (DateOnly.TryParseExact(Get(RosterField.DateOfBirth), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var existingDob)
            && squad.Any(a => a.DateOfBirth == existingDob
                && string.Equals(a.FirstName, first, StringComparison.OrdinalIgnoreCase) && string.Equals(a.LastName, last, StringComparison.OrdinalIgnoreCase)))
        {
            return new RosterRow(rowNumber, values, [], null, AlreadyInSquad: true);
        }

        foreach (var field in Required.Where(f => Get(f).Length == 0))
        {
            issues.Add(new(field, $"{Label(field)} is missing"));
        }
        foreach (var (field, name) in new[] { (RosterField.FirstName, first), (RosterField.LastName, last) }.Where(n => n.Item2.Length > MaxNameLength))
        {
            issues.Add(new(field, $"{Label(field)} is longer than {MaxNameLength} characters"));
        }

        DateOnly? dob = null;
        if (Get(RosterField.DateOfBirth) is { Length: > 0 } dobText)
        {
            if (DateOnly.TryParseExact(dobText, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                int age = new Athlete { FirstName = "", LastName = "", PositionLabel = "", DateOfBirth = d }.AgeOn(today);
                if (age is < OnboardingRules.MinAge or > OnboardingRules.MaxAge)
                {
                    issues.Add(new(RosterField.DateOfBirth, $"gives an age of {age}: squad members are {OnboardingRules.MinAge}–{OnboardingRules.MaxAge}"));
                }
                else
                {
                    dob = d;
                }
            }
            else
            {
                issues.Add(new(RosterField.DateOfBirth, $"'{dobText}' isn't a date: use 2008-03-14 or 14/03/2008"));
            }
        }

        (Position Position, string Label)? position = null;
        if (Get(RosterField.Position) is { Length: > 0 } posText)
        {
            if (Positions.TryGetValue(posText, out var p))
            {
                position = p;
            }
            else
            {
                issues.Add(new(RosterField.Position, $"'{posText}' isn't a position: use GK, CB, FB (LB/RB), CM (CDM/CAM), W (LW/RW) or ST"));
            }
        }

        int? shirt = null;
        if (Get(RosterField.ShirtNumber) is { Length: > 0 } shirtText)
        {
            if (!int.TryParse(shirtText, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n is < 1 or > 99)
            {
                issues.Add(new(RosterField.ShirtNumber, $"'{shirtText}' must be a number from 1 to 99"));
            }
            else if (shirtsInFile.TryGetValue(n, out int otherRow))
            {
                issues.Add(new(RosterField.ShirtNumber, $"{n} is also used on row {otherRow}"));
            }
            else
            {
                shirtsInFile[n] = rowNumber;
                shirt = n;
            }
        }

        var foot = DominantFoot.Right;
        if (Get(RosterField.DominantFoot) is { Length: > 0 } footText)
        {
            string normal = footText.ToUpperInvariant() switch { "L" => "Left", "R" => "Right", "B" => "Both", _ => footText };
            if (!Enum.TryParse(normal, true, out foot) || !Enum.IsDefined(foot) || int.TryParse(normal, out _))
            {
                issues.Add(new(RosterField.DominantFoot, $"'{footText}' must be Left, Right or Both"));
            }
        }

        double? height = Number(RosterField.HeightCm, OnboardingRules.MinHeightCm, OnboardingRules.MaxHeightCm);
        double? mass = Number(RosterField.MassKg, OnboardingRules.MinMassKg, OnboardingRules.MaxMassKg);

        if (shirt is { } s && takenShirts.TryGetValue(s, out string? holder))
        {
            issues.Add(new(RosterField.ShirtNumber, $"{s} is already {holder}'s number"));
        }

        Athlete? athlete = issues.Count == 0
            ? new Athlete
            {
                SquadId = squadId,
                FirstName = first,
                LastName = last,
                DateOfBirth = dob!.Value,
                Position = position!.Value.Position,
                PositionLabel = position.Value.Label,
                ShirtNumber = shirt!.Value,
                DominantFoot = foot,
                HeightCm = height!.Value,
                MassKg = mass!.Value,
                Status = AvailabilityStatus.Available,
                JoinedOn = today,
                IsSynthetic = false,
            }
            : null;
        return new RosterRow(rowNumber, values, issues, athlete, AlreadyInSquad: false);

        double? Number(RosterField field, double min, double max)
        {
            if (Get(field) is not { Length: > 0 } text)
            {
                return null;
            }
            if (double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= min && v <= max)
            {
                return Math.Round(v, 1);
            }
            issues.Add(new(field, $"'{text}' must be a number from {min} to {max}"));
            return null;
        }
    }

    /// <summary>Field → header: the user's choices first, then the first header whose name matches an alias.</summary>
    private static Dictionary<RosterField, string?> Map(List<string> headers, IReadOnlyDictionary<string, string>? chosen)
    {
        static string Norm(string s) => new([.. s.ToLowerInvariant().Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '_' or '(' or ')'))]);
        var result = new Dictionary<RosterField, string?>();
        foreach (var field in Enum.GetValues<RosterField>())
        {
            if (chosen is not null && chosen.TryGetValue(field.ToString(), out string? header))
            {
                result[field] = headers.Contains(header) ? header : null;   // an empty choice leaves the field unmapped
                continue;
            }
            result[field] = headers.FirstOrDefault(h => Aliases[field].Contains(Norm(h)) && !result.ContainsValue(h));
        }
        return result;
    }

    private static string Cell(List<string> record, int index) => index >= 0 && index < record.Count ? record[index] : "";

    /// <summary>RFC 4180 records: quoted fields may contain the separator, quotes ("") and line breaks.</summary>
    private static List<List<string>> Records(string text)
    {
        string firstLine = text.Split('\n')[0];
        char separator = firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',') ? ';' : ',';
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') { quoted = false; }
                else { field.Append(c); }
            }
            else if (c == '"') { quoted = true; }
            else if (c == separator) { record.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { i++; }
                record.Add(field.ToString()); field.Clear();
                records.Add(record); record = [];
            }
            else { field.Append(c); }
        }
        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }
        return [.. records.Where(r => r.Any(cell => cell.Length > 0))];
    }
}
