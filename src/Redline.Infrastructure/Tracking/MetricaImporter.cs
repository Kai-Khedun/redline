using System.Globalization;
using Redline.Domain;

namespace Redline.Infrastructure.Tracking;

/// <summary>
/// Imports Metrica Sports sample data (github.com/metrica-sports/sample-data; no formal licence, acknowledgement
/// requested): one CSV per team at 25 Hz. Three header rows (team, shirt number, column names), then
/// <c>Period,Frame,Time [s],&lt;x,y per player&gt;…,Ball x,Ball y</c>. Coordinates are normalised 0–1 from the top-left
/// corner of a 105 × 68 m pitch; missing positions are "NaN". Metrica has no detected/extrapolated flag.
/// Verified against the published format description and a hand-made fixture, not yet against a full match file.
/// </summary>
/// <param name="homeCsvPath">The home team's RawTrackingData CSV.</param>
/// <param name="awayCsvPath">The away team's RawTrackingData CSV.</param>
public sealed class MetricaImporter(string homeCsvPath, string awayCsvPath) : ITrackingImporter
{
    /// <summary>Metrica sample tracking is 25 frames per second (frames 0.04 s apart).</summary>
    public const double FrameRateHz = 25;

    /// <summary>The sample data is normalised to a 105 × 68 m pitch.</summary>
    public const double PitchLengthM = 105;

    /// <inheritdoc cref="PitchLengthM"/>
    public const double PitchWidthM = 68;

    /// <summary>The second half starts at 45:00 on the match clock.</summary>
    private const double SecondHalfStartClockS = 45 * 60;

    /// <inheritdoc />
    public TrackingSource Source => TrackingSource.Metrica;

    /// <inheritdoc />
    public NormalisedTracking Import()
    {
        var home = TeamFile.Read(homeCsvPath);
        var away = TeamFile.Read(awayCsvPath);

        var players = new List<TrackedPlayer>();
        var homeIds = AddPlayers(players, home, TeamSide.Home);
        var awayIds = AddPlayers(players, away, TeamSide.Away);
        var awayByFrame = away.Rows.ToDictionary(r => r.Frame);

        var frames = new List<TrackingFrame>();
        foreach (var row in home.Rows)
        {
            var positions = new List<PlayerPosition>();
            Collect(positions, row, homeIds);
            if (awayByFrame.TryGetValue(row.Frame, out var awayRow))
            {
                Collect(positions, awayRow, awayIds);
            }
            if (positions.Count == 0)
            {
                continue;
            }
            BallPosition? ball = row.Ball is { } b ? new BallPosition(ToX(b.X), ToY(b.Y), null, true) : null;
            frames.Add(new TrackingFrame(row.Frame, row.Period, ball, positions));
        }

        var periods = frames.GroupBy(f => f.Period).OrderBy(g => g.Key)
            .Select(g => new TrackingPeriod(g.Key, g.First().Frame, g.Last().Frame, g.Key == 1 ? 0 : SecondHalfStartClockS))
            .ToList();
        var manifest = new TrackingManifest
        {
            Source = TrackingSource.Metrica,
            SourceMatchId = Path.GetFileNameWithoutExtension(homeCsvPath),
            SourceDescription = "Metrica Sports sample data: optical tracking at 25 Hz",
            Credit = "Tracking data: Metrica Sports sample data (github.com/metrica-sports/sample-data), used with acknowledgement.",
            Licence = "No formal licence; acknowledgement requested",
            FrameRateHz = FrameRateHz,
            PitchLengthM = PitchLengthM,
            PitchWidthM = PitchWidthM,
            HasDetectionFlags = false,
            HomeTeamName = "Home",
            AwayTeamName = "Away",
            Periods = periods,
            Players = players,
        };
        return new NormalisedTracking(manifest, frames);
    }

    /// <summary>Normalised x (0 = left goal line) to metres from the centre spot.</summary>
    private static double ToX(double x) => (x - 0.5) * PitchLengthM;

    /// <summary>Normalised y (0 = top touchline, pointing down) to metres from the centre spot, pointing up.</summary>
    private static double ToY(double y) => (0.5 - y) * PitchWidthM;

    private static Dictionary<int, int> AddPlayers(List<TrackedPlayer> players, TeamFile file, TeamSide team)
    {
        var ids = new Dictionary<int, int>();
        for (int column = 0; column < file.ShirtNumbers.Count; column++)
        {
            if (!file.Rows.Any(r => r.Players[column] is not null))
            {
                continue; // never on the pitch
            }
            int objectId = players.Count + 1;
            ids[column] = objectId;
            int number = file.ShirtNumbers[column];
            players.Add(new TrackedPlayer(objectId, team, number, "", "Unknown", $"{team} #{number}"));
        }
        return ids;
    }

    private static void Collect(List<PlayerPosition> positions, TeamRow row, Dictionary<int, int> ids)
    {
        foreach (var (column, objectId) in ids)
        {
            if (row.Players[column] is { } p)
            {
                positions.Add(new PlayerPosition(objectId, ToX(p.X), ToY(p.Y), true));
            }
        }
    }

    private sealed record TeamRow(int Period, int Frame, (double X, double Y)?[] Players, (double X, double Y)? Ball);

    private sealed record TeamFile(IReadOnlyList<int> ShirtNumbers, IReadOnlyList<TeamRow> Rows)
    {
        /// <summary>Columns 0–2 are Period, Frame, Time; then x,y per player; the last two are the ball.</summary>
        public static TeamFile Read(string path)
        {
            using var reader = new StreamReader(path);
            _ = reader.ReadLine(); // team names
            string[] numbers = (reader.ReadLine() ?? throw new InvalidDataException($"{path}: missing shirt-number row.")).Split(',');
            string[] names = (reader.ReadLine() ?? throw new InvalidDataException($"{path}: missing column-name row.")).Split(',');
            int ballColumn = Array.FindIndex(names, n => n.Trim().Equals("Ball", StringComparison.OrdinalIgnoreCase));
            if (ballColumn < 3)
            {
                throw new InvalidDataException($"{path}: no Ball column.");
            }
            int playerCount = (ballColumn - 3) / 2;
            var shirts = Enumerable.Range(0, playerCount)
                .Select(i => int.TryParse(numbers[3 + 2 * i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0)
                .ToList();

            var rows = new List<TeamRow>();
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }
                string[] c = line.Split(',');
                var positions = new (double X, double Y)?[playerCount];
                for (int i = 0; i < playerCount; i++)
                {
                    positions[i] = Pair(c[3 + 2 * i], c[4 + 2 * i]);
                }
                rows.Add(new TeamRow(
                    int.Parse(c[0], CultureInfo.InvariantCulture),
                    int.Parse(c[1], CultureInfo.InvariantCulture),
                    positions,
                    Pair(c[ballColumn], c[ballColumn + 1])));
            }
            return new TeamFile(shirts, rows);
        }

        private static (double X, double Y)? Pair(string x, string y) =>
            double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out double xv)
            && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out double yv)
            && !double.IsNaN(xv) && !double.IsNaN(yv)
                ? (xv, yv) : null;
    }
}
