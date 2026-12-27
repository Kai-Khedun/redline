using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Redline.Infrastructure.Tracking;

/// <summary>One position read from a run file.</summary>
public readonly record struct FileFix(double TimeS, double LatitudeDeg, double LongitudeDeg, double? AccuracyM);

/// <summary>What a run file holds.</summary>
/// <param name="Source">Gpx, Tcx or Csv.</param>
/// <param name="StartedOn">The day of the first point, if the file has dates.</param>
public sealed record RunFile(string Source, DateOnly? StartedOn, IReadOnlyList<FileFix> Fixes);

/// <summary>The file can't be used; the message is written for the person who uploaded it.</summary>
public sealed class RunFileException(string message) : Exception(message);

/// <summary>
/// Reads a run from the files people can really get: GPX (Strava "Export GPX", most phone apps), TCX (Garmin Connect) and
/// CSV with time, latitude and longitude columns, which is what vest systems export (e.g. Catapult's 10 Hz sensor export).
/// </summary>
public static class RunFileReader
{
    private const int MaxFixes = 80_000; // over two hours at 10 Hz
    private const int CsvHeaderSearchLines = 30;

    private static readonly string[] TimeNames = ["seconds", "elapsed", "elapsed time", "time", "timestamp", "utc", "datetime"];
    private static readonly string[] LatNames = ["latitude", "lat", "position_lat", "latitude (deg)"];
    private static readonly string[] LonNames = ["longitude", "lon", "lng", "long", "position_long", "longitude (deg)"];
    private static readonly string[] AccuracyNames = ["accuracy", "horizontal accuracy", "horizontalaccuracy", "accuracy (m)"];

    public static RunFile Read(string fileName, string content)
    {
        string text = content.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if (text.Length == 0)
        {
            throw new RunFileException("That file is empty.");
        }
        if (fileName.EndsWith(".fit", StringComparison.OrdinalIgnoreCase))
        {
            throw new RunFileException("That's a .fit file, which Redline can't read yet. On Strava choose \"Export GPX\", or on Garmin Connect \"Export to TCX\", and drop that in.");
        }
        var file = text[0] == '<' ? ReadXml(text) : ReadCsv(text);
        return file.Fixes.Count switch
        {
            < 2 => throw new RunFileException("There are no positions in that file. Was it an indoor activity?"),
            > MaxFixes => throw new RunFileException("That recording is too long. Try one shorter than two hours."),
            _ => file,
        };
    }

    private static RunFile ReadXml(string text)
    {
        XDocument xml;
        try
        {
            // No DTDs and no external files: an uploaded document must not be able to fetch or expand anything.
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            xml = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            throw new RunFileException("That file is damaged or isn't a GPX or TCX file.");
        }
        bool tcx = xml.Root?.Name.LocalName == "TrainingCenterDatabase";
        var points = xml.Descendants().Where(e => e.Name.LocalName == (tcx ? "Trackpoint" : "trkpt")).ToList();
        var fixes = new List<FileFix>(points.Count);
        DateTimeOffset? start = null;
        bool untimed = false;
        foreach (var point in points)
        {
            string? Child(string name) => point.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
            string? lat = tcx ? Child("LatitudeDegrees") : point.Attribute("lat")?.Value;
            string? lon = tcx ? Child("LongitudeDegrees") : point.Attribute("lon")?.Value;
            if (!Number(lat, out double latitude) || !Number(lon, out double longitude) || !OnEarth(latitude, longitude))
            {
                continue; // e.g. a TCX trackpoint with a heart rate but no position
            }
            string? time = Child(tcx ? "Time" : "time");
            if (!DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            {
                untimed = true;
                continue;
            }
            start ??= at;
            fixes.Add(new FileFix((at - start.Value).TotalSeconds, latitude, longitude, null));
        }
        if (fixes.Count < 2 && untimed)
        {
            throw new RunFileException("That file has a route but no times, so there's no speed to show. Export the activity itself, not the planned route.");
        }
        return new RunFile(tcx ? "Tcx" : "Gpx", start is { } s ? DateOnly.FromDateTime(s.UtcDateTime) : null, fixes);
    }

    private static RunFile ReadCsv(string text)
    {
        var lines = text.Split('\n');
        // Vest exports often start with a few lines about the session; the header is the first line with a latitude column.
        for (int i = 0; i < Math.Min(lines.Length, CsvHeaderSearchLines); i++)
        {
            char separator = lines[i].Count(c => c == ';') > lines[i].Count(c => c == ',') ? ';' : ',';
            var header = lines[i].Split(separator).Select(h => h.Trim().Trim('"').ToLowerInvariant()).ToList();
            int Column(string[] names) => names.Select(n => header.IndexOf(n)).FirstOrDefault(c => c >= 0, -1);
            int lat = Column(LatNames), lon = Column(LonNames), time = Column(TimeNames), accuracy = Column(AccuracyNames);
            if (lat < 0 || lon < 0)
            {
                continue;
            }
            if (time < 0)
            {
                throw new RunFileException("That spreadsheet has positions but no time column. Redline needs a column called \"Time\", \"Seconds\" or \"Timestamp\".");
            }
            var fixes = new List<FileFix>(lines.Length - i);
            double? firstS = null;
            DateOnly? day = null;
            foreach (string line in lines.Skip(i + 1))
            {
                var cells = line.Split(separator);
                string? Cell(int c) => c >= 0 && c < cells.Length ? cells[c].Trim().Trim('"') : null;
                if (!Number(Cell(lat), out double latitude) || !Number(Cell(lon), out double longitude) || !OnEarth(latitude, longitude) || !Seconds(Cell(time), out double at, out var date))
                {
                    continue;
                }
                firstS ??= at;
                day ??= date;
                fixes.Add(new FileFix(at - firstS.Value, latitude, longitude, Number(Cell(accuracy), out double error) ? error : null));
            }
            return new RunFile("Csv", day, fixes);
        }
        throw new RunFileException("Redline couldn't find positions in that file. It reads GPX, TCX, and spreadsheets (CSV) with time, latitude and longitude columns.");
    }

    /// <summary>Seconds from a plain number, a Unix time in ms, or a date and time.</summary>
    internal static bool Seconds(string? cell, out double seconds, out DateOnly? day)
    {
        day = null;
        if (Number(cell, out seconds))
        {
            if (seconds > 1e11) // milliseconds since 1970
            {
                day = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds((long)seconds).UtcDateTime);
                seconds /= 1000;
            }
            return true;
        }
        if (DateTimeOffset.TryParse(cell, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
        {
            (seconds, day) = (at.ToUnixTimeMilliseconds() / 1000.0, DateOnly.FromDateTime(at.UtcDateTime));
            return true;
        }
        return false;
    }

    internal static bool Number(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>Vests write 0, 0 while they look for satellites.</summary>
    internal static bool OnEarth(double lat, double lon) => Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 && (lat != 0 || lon != 0);
}
