using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Redline.Infrastructure.Tracking;

/// <summary>
/// Reads and writes normalised tracking as a folder with two files: manifest.json (match information) and
/// frames.csv.gz, one row per object per frame: <c>frame,period,object,x_m,y_m,z_m,detected</c>. Object 0 is the ball.
/// Frames live in files, not database rows (brief §6).
/// </summary>
public static class TrackingStore
{
    /// <summary>Manifest file name.</summary>
    public const string ManifestFile = "manifest.json";

    /// <summary>Frames file name.</summary>
    public const string FramesFile = "frames.csv.gz";

    /// <summary>Object id of the ball in the frames file.</summary>
    public const int BallObjectId = 0;

    private const string Header = "frame,period,object,x_m,y_m,z_m,detected";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Writes the dataset into <paramref name="directory"/>, replacing any files already there.</summary>
    public static void Write(string directory, NormalisedTracking tracking)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, ManifestFile), JsonSerializer.Serialize(tracking.Manifest, Json) + "\n", new UTF8Encoding(false));

        using var file = File.Create(Path.Combine(directory, FramesFile));
        using var gzip = new GZipStream(file, CompressionLevel.SmallestSize);
        using var writer = new StreamWriter(gzip, new UTF8Encoding(false)) { NewLine = "\n" };
        writer.WriteLine(Header);
        foreach (var frame in tracking.Frames)
        {
            if (frame.Ball is { } ball)
            {
                writer.WriteLine(Row(frame, BallObjectId, ball.XM, ball.YM, ball.ZM, ball.IsDetected));
            }
            foreach (var p in frame.Players)
            {
                writer.WriteLine(Row(frame, p.ObjectId, p.XM, p.YM, null, p.IsDetected));
            }
        }
    }

    /// <summary>Reads only the manifest.</summary>
    public static TrackingManifest ReadManifest(string directory) =>
        JsonSerializer.Deserialize<TrackingManifest>(File.ReadAllText(Path.Combine(directory, ManifestFile)), Json)
        ?? throw new InvalidDataException($"Empty tracking manifest in {directory}.");

    /// <summary>Reads the manifest and every frame.</summary>
    public static NormalisedTracking Read(string directory)
    {
        var manifest = ReadManifest(directory);
        var frames = new List<TrackingFrame>();

        using var file = File.OpenRead(Path.Combine(directory, FramesFile));
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        if (reader.ReadLine() != Header)
        {
            throw new InvalidDataException($"Unexpected header in {FramesFile}: expected \"{Header}\".");
        }

        int currentFrame = -1, currentPeriod = 0;
        BallPosition? ball = null;
        var players = new List<PlayerPosition>();
        void Flush()
        {
            if (currentFrame >= 0)
            {
                frames.Add(new TrackingFrame(currentFrame, currentPeriod, ball, players));
            }
            ball = null;
            players = [];
        }

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            string[] c = line.Split(',');
            if (c.Length != 7)
            {
                throw new InvalidDataException($"Bad row in {FramesFile}: \"{line}\".");
            }
            int frame = Int(c[0]);
            if (frame != currentFrame)
            {
                Flush();
                currentFrame = frame;
                currentPeriod = Int(c[1]);
            }
            int objectId = Int(c[2]);
            double x = Num(c[3]), y = Num(c[4]);
            bool detected = c[6] == "1";
            if (objectId == BallObjectId)
            {
                ball = new BallPosition(x, y, c[5].Length == 0 ? null : Num(c[5]), detected);
            }
            else
            {
                players.Add(new PlayerPosition(objectId, x, y, detected));
            }
        }
        Flush();
        return new NormalisedTracking(manifest, frames);
    }

    private static string Row(TrackingFrame frame, int objectId, double x, double y, double? z, bool detected) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{frame.Frame},{frame.Period},{objectId},{x:0.00},{y:0.00},{(z is { } zm ? zm.ToString("0.00", CultureInfo.InvariantCulture) : "")},{(detected ? 1 : 0)}");

    private static int Int(string s) => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);

    private static double Num(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
}
