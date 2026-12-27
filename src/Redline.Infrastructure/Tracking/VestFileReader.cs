using System.Globalization;

namespace Redline.Infrastructure.Tracking;

/// <summary>One player's recording from a vest system's file.</summary>
/// <param name="Device">The vest's number, if the file says.</param>
/// <param name="PlayerName">The player's name in the vest system, if the file says.</param>
/// <param name="StartedUtc">When it began, if the file says so without doubt.</param>
/// <param name="Fixes">Positions in the order of the file.</param>
/// <param name="Simulated">The file says it came from pretend vests ("# Simulated : yes").</param>
public sealed record VestRecording(string? Device, string? PlayerName, DateTime? StartedUtc, IReadOnlyList<FileFix> Fixes, bool Simulated);

/// <summary>
/// Reads the 10 Hz spreadsheets (CSV) vest systems export: one player per file, or a whole squad in one file with a column
/// for the vest or the player. Columns are found by name, so their order doesn't matter. The layouts it knows are taken from
/// public files: the OpenField export, with lines such as "# DeviceId : 71" and "# Athlete: "Name"" above the table, and the
/// short names of Catapult's cloud (ts, cs, lat, long). Files are read line by line: a whole squad's is over 100 MB.
/// </summary>
public static class VestFileReader
{
    /// <summary>Twenty players for two hours, ten times a second.</summary>
    public const int MaxFixesPerFile = 1_500_000;
    private const int MaxRecordings = 60;
    private const int LinesBeforeTable = 40;
    private const int MaxColumns = 100;
    private const int MaxLineLength = 4_000;

    private static readonly string[] DeviceNames = ["device", "deviceid", "devicename", "deviceserial", "vest", "vestid", "unit", "unitid", "serial", "serialnumber"];
    private static readonly string[] PlayerNames = ["player", "playername", "playerdisplayname", "athlete", "athletename", "name"];
    private static readonly string[] LatNames = ["latitude", "lat", "latitudedeg"];
    private static readonly string[] LonNames = ["longitude", "long", "lon", "lng", "longitudedeg"];
    private static readonly string[] SecondsNames = ["seconds", "elapsed", "elapsedtime", "elapsedseconds", "ts", "timestamp", "time", "utc", "datetime"];
    private static readonly string[] CentisecondNames = ["cs", "centiseconds"];

    /// <summary>
    /// How OpenField writes a moment. Whether the day or the month comes first changes nothing here: only the time between
    /// two rows is used, and the date is left for the staff to choose.
    /// </summary>
    private static readonly string[] DayFirst = ["dd/MM/yyyy HH:mm:ss.FFF", "dd/MM/yyyy HH:mm:ss,FFF"];

    /// <summary>Where each thing is in the table (−1: not there), and how its cells are separated.</summary>
    private sealed record Table(char Separator, bool DecimalComma, int Time, int Centiseconds, int Lat, int Lon, int Device, int Player);

    /// <summary>One recording while it is being read.</summary>
    private sealed class Building(string? device, string? player)
    {
        public string? Device { get; } = device;
        public string? Player { get; } = player;
        public DateTime? StartedUtc { get; set; }
        public double FirstS { get; set; }
        public List<FileFix> Fixes { get; } = [];
    }

    public static async Task<IReadOnlyList<VestRecording>> ReadAsync(TextReader reader, CancellationToken ct = default)
    {
        string? device = null, player = null;
        DateTime? startedUtc = null;
        bool simulated = false;
        Table? table = null;
        var recordings = new Dictionary<(string?, string?), Building>();
        int lines = 0, fixes = 0;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            lines++;
            if (line.Length > MaxLineLength)
            {
                throw new RunFileException("That isn't a vest system's spreadsheet.");
            }
            if (table is null)
            {
                if (lines > LinesBeforeTable)
                {
                    break;
                }
                table = FindTable(line);
                if (table is null)
                {
                    ReadNote(line, ref device, ref player, ref startedUtc, ref simulated);
                }
                continue;
            }
            fixes += ReadRow(line, table, recordings, device, player, startedUtc) ? 1 : 0;
            if (fixes > MaxFixesPerFile || recordings.Count > MaxRecordings)
            {
                throw new RunFileException("That file is too big. Export one session at a time.");
            }
        }
        if (table is null)
        {
            throw new RunFileException("Redline couldn't find positions in that file. It needs a spreadsheet (CSV) with time, latitude and longitude columns: the 10 Hz export of your vest system, not its summary report.");
        }
        return [.. recordings.Values.Where(r => r.Fixes.Count > 1).Select(r => new VestRecording(r.Device, r.Player, r.StartedUtc, r.Fixes, simulated))];
    }

    /// <summary>The line with the column names, or null if this isn't it.</summary>
    private static Table? FindTable(string line)
    {
        char separator = line.Count(c => c == ';') > line.Count(c => c == ',') ? ';' : line.Contains('\t') ? '\t' : ',';
        var names = line.TrimStart('\uFEFF').Split(separator).Select(Simple).ToList();
        int Column(string[] known) => known.Select(n => names.IndexOf(n)).FirstOrDefault(c => c >= 0, -1);
        int lat = Column(LatNames), lon = Column(LonNames);
        if (lat < 0 || lon < 0 || names.Count > MaxColumns)
        {
            return null;
        }
        int time = Column(SecondsNames);
        return time >= 0
            ? new Table(separator, DecimalComma: separator == ';', time, Column(CentisecondNames), lat, lon, Column(DeviceNames), Column(PlayerNames))
            : throw new RunFileException("That spreadsheet has positions but no time column. Redline needs a column called \"Seconds\", \"Time\" or \"Timestamp\".");
    }

    /// <summary>A line above the table: "# DeviceId : 71", "# Athlete: "Name"" or "# CentisecTime : 155539529240".</summary>
    private static void ReadNote(string line, ref string? device, ref string? player, ref DateTime? startedUtc, ref bool simulated)
    {
        foreach (string part in line.Split(','))
        {
            int colon = part.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }
            string key = Simple(part[..colon]), value = part[(colon + 1)..].Trim(' ', '"', '\t');
            if (value.Length == 0)
            {
                continue;
            }
            switch (key)
            {
                case "simulated": simulated = true; break;
                case "deviceid": device ??= value; break;
                case "athlete" or "player": player ??= value; break;
                // Hundredths of a second since 1970. The written "Reference time" isn't used: it can be day or month first.
                case "centisectime" when long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long cs) && cs > 0:
                    startedUtc ??= UnixTime(cs / 100.0);
                    break;
            }
        }
    }

    private static bool ReadRow(string line, Table table, Dictionary<(string?, string?), Building> recordings, string? fileDevice, string? filePlayer, DateTime? fileStart)
    {
        var text = line.AsSpan();
        Span<Range> cells = stackalloc Range[MaxColumns];
        int count = text.Split(cells, table.Separator);
        if (!Cell(text, cells, count, table.Lat, table.DecimalComma, out double lat) || !Cell(text, cells, count, table.Lon, table.DecimalComma, out double lon)
            || !RunFileReader.OnEarth(lat, lon) || !Time(text, cells, count, table, out double at, out var clock))
        {
            return false; // the vest was still looking for satellites, or the row is damaged
        }
        string? device = Words(text, cells, count, table.Device) ?? fileDevice, player = Words(text, cells, count, table.Player) ?? filePlayer;
        if (!recordings.TryGetValue((device, player), out var recording))
        {
            recordings[(device, player)] = recording = new Building(device, player) { FirstS = at, StartedUtc = clock ?? fileStart };
        }
        recording.Fixes.Add(new FileFix(at - recording.FirstS, lat, lon, null));
        return true;
    }

    /// <summary>Seconds from the time column, and the moment itself where the file leaves no doubt about it.</summary>
    private static bool Time(ReadOnlySpan<char> text, Span<Range> cells, int count, Table table, out double seconds, out DateTime? clock)
    {
        const double y2001 = 1e9; // more seconds than this is a date, not a stopwatch
        clock = null;
        if (Cell(text, cells, count, table.Time, table.DecimalComma, out seconds))
        {
            if (table.Centiseconds >= 0 && Cell(text, cells, count, table.Centiseconds, table.DecimalComma, out double cs))
            {
                seconds += cs / 100;
            }
            seconds = seconds > 100 * y2001 ? seconds / 1000 : seconds; // milliseconds
            clock = seconds > y2001 ? UnixTime(seconds) : null;
            return true;
        }
        string written = table.Time < count ? text[cells[table.Time]].Trim().Trim('"').ToString() : "";
        if (DateTime.TryParseExact(written, DayFirst, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
        {
            seconds = (at - DateTime.UnixEpoch).TotalSeconds;
            return true;
        }
        return RunFileReader.Seconds(written, out seconds, out _);
    }

    private static bool Cell(ReadOnlySpan<char> text, Span<Range> cells, int count, int column, bool decimalComma, out double value)
    {
        value = 0;
        if (column < 0 || column >= count)
        {
            return false;
        }
        var cell = text[cells[column]].Trim().Trim('"');
        return decimalComma && cell.Contains(',')
            ? RunFileReader.Number(cell.ToString().Replace(',', '.'), out value)
            : double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    private static string? Words(ReadOnlySpan<char> text, Span<Range> cells, int count, int column)
    {
        const int longest = 64;
        if (column < 0 || column >= count)
        {
            return null;
        }
        var cell = text[cells[column]].Trim().Trim('"').Trim();
        return cell.Length is 0 or > longest ? null : cell.ToString();
    }

    private static DateTime UnixTime(double seconds) => DateTime.UnixEpoch.AddSeconds(Math.Min(seconds, 253_402_300_799)); // the year 9999

    /// <summary>"Device Id", "DeviceId" and "device_id" are the same column; so are "Latitude (deg)" and "latitude deg".</summary>
    private static string Simple(string name) => new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}
