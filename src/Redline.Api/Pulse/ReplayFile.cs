using System.Text.Json;
using System.Text.Json.Serialization;
using Redline.Analytics;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Pulse;

/// <summary>What stays readable at the top of a replay file.</summary>
public sealed record ReplayFileHeader(int SessionId, string Title, int FrameCount, TrackingManifest Manifest, IReadOnlyList<ReplayFilePlayer> Players);

/// <summary>A player in a replay file: an index into the manifest's players, and the frames they appear in.</summary>
public sealed record ReplayFilePlayer(int ObjectId, int FirstIndex, int LastIndex);

/// <summary>Reads and writes the header without reflection, which the browser build needs.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ReplayFileHeader))]
internal sealed partial class ReplayFileJson : JsonSerializerContext;

/// <summary>
/// A prepared replay as one small file, for the online copy: the meters are already worked out, so a browser can play the
/// match instead of analysing 1.2 million positions first. It holds what <see cref="PulseStream"/> sends, at the same
/// rounding: positions and speeds to the centimetre, distances to the decimetre.
/// <para>
/// Every value is a whole number stored as the change from the one before (or the change of that change, for smooth
/// movement). Those are nearly all tiny, so each takes one byte, and the file compresses to under 2 MB. Unpacking a whole
/// match takes a browser five seconds, so the players' values come in blocks of a minute, unpacked when playback gets there.
/// </para>
/// </summary>
public static class ReplayFile
{
    /// <summary>One minute at 10 frames a second.</summary>
    private const int BlockFrames = 600;
    private const int Centi = 100;
    private const int Deci = 10;
    /// <summary>Stored in place of a speed that isn't known.</summary>
    private const int NoSpeed = -1;

    /// <summary>One value a player has in every frame: how to read it from a replay, and how to put it back.</summary>
    /// <param name="Smooth">Store the change of the change instead of the change: smaller for something that glides, like a position.</param>
    private sealed record Column(bool Smooth, Func<ReplayPlayer, int, int> Get, Action<ReplayPlayer, int, int> Set);

    private static readonly Column[] Columns =
    [
        new(false, (p, i) => (int)p.State[i], (p, i, v) => p.State[i] = (PresenceState)v),
        new(true, (p, i) => Whole(p.X[i], Centi), (p, i, v) => p.X[i] = v / (float)Centi),
        new(true, (p, i) => Whole(p.Y[i], Centi), (p, i, v) => p.Y[i] = v / (float)Centi),
        new(false, (p, i) => Speed(p.SpeedMs[i]), (p, i, v) => p.SpeedMs[i] = Speed(v)),
        new(false, (p, i) => Speed(p.PeakSpeedMs[i]), (p, i, v) => p.PeakSpeedMs[i] = Speed(v)),
        new(false, (p, i) => Whole(p.DistanceM[i], Deci), (p, i, v) => p.DistanceM[i] = v / (float)Deci),
        new(false, (p, i) => Whole(p.WalkDistanceM[i], Deci), (p, i, v) => p.WalkDistanceM[i] = v / (float)Deci),
        new(false, (p, i) => Whole(p.JogDistanceM[i], Deci), (p, i, v) => p.JogDistanceM[i] = v / (float)Deci),
        new(false, (p, i) => Whole(p.HsrDistanceM[i], Deci), (p, i, v) => p.HsrDistanceM[i] = v / (float)Deci),
        new(false, (p, i) => Whole(p.SprintDistanceM[i], Deci), (p, i, v) => p.SprintDistanceM[i] = v / (float)Deci),
        new(false, (p, i) => Whole(p.EstimatedDistanceM[i], Deci), (p, i, v) => p.EstimatedDistanceM[i] = v / (float)Deci),
        new(false, (p, i) => p.HsrEfforts[i], (p, i, v) => p.HsrEfforts[i] = (ushort)v),
        new(false, (p, i) => p.SprintEfforts[i], (p, i, v) => p.SprintEfforts[i] = (ushort)v),
        new(false, (p, i) => p.Accels[i], (p, i, v) => p.Accels[i] = (ushort)v),
        new(false, (p, i) => p.Decels[i], (p, i, v) => p.Decels[i] = (ushort)v),
    ];

    public static void Write(Stream output, ReplayDataset d)
    {
        var players = d.Players.Where(p => p is not null).ToList();
        var header = new ReplayFileHeader(d.SessionId, d.Title, d.FrameCount, d.Manifest,
            [.. players.Select(p => new ReplayFilePlayer(p.Info.ObjectId, p.FirstIndex, p.LastIndex))]);
        using var w = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(JsonSerializer.Serialize(header, ReplayFileJson.Default.ReplayFileHeader));

        // The match itself: these are read in one go.
        WriteValues(w, 0, d.FrameCount, i => d.Period[i]);
        WriteValues(w, 0, d.FrameCount, i => Whole(d.ClockS[i], Deci));
        WriteValues(w, 0, d.FrameCount, i => d.Tracked[i] ? 1 : 0);
        WriteValues(w, 0, d.FrameCount, i => float.IsNaN(d.Ball[i * 3]) ? 0 : d.BallDetected[i] ? 2 : 1);
        for (int axis = 0; axis < 3; axis++)
        {
            int a = axis;
            WriteValues(w, 0, d.FrameCount, i => float.IsNaN(d.Ball[i * 3 + a]) ? 0 : Whole(d.Ball[i * 3 + a], Centi));
        }

        // The players, a minute at a time, each block with its length in front so a reader can step over it.
        foreach (var p in players)
        {
            for (int from = 0; from < p.X.Length; from += BlockFrames)
            {
                int to = Math.Min(from + BlockFrames, p.X.Length);
                using var block = new MemoryStream();
                using (var values = new BinaryWriter(block, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    foreach (var column in Columns)
                    {
                        WriteValues(values, from, to, i => column.Get(p, i), column.Smooth);
                    }
                }
                w.Write((int)block.Length);
                w.Write(block.GetBuffer(), 0, (int)block.Length);
            }
        }
    }

    public static ReplayDataset Read(byte[] file)
    {
        var r = new BinaryReader(new MemoryStream(file, writable: false));
        var header = JsonSerializer.Deserialize(r.ReadString(), ReplayFileJson.Default.ReplayFileHeader)
            ?? throw new InvalidDataException("The replay file has no header.");
        int n = header.FrameCount;
        var period = new int[n];
        var clock = new double[n];
        var tracked = new bool[n];
        var ballState = new int[n];
        var ball = new float[n * 3];
        ReadValues(r, 0, n, (i, v) => period[i] = v);
        ReadValues(r, 0, n, (i, v) => clock[i] = v / (double)Deci);
        ReadValues(r, 0, n, (i, v) => tracked[i] = v == 1);
        ReadValues(r, 0, n, (i, v) => ballState[i] = v);
        for (int axis = 0; axis < 3; axis++)
        {
            int a = axis;
            ReadValues(r, 0, n, (i, v) => ball[i * 3 + a] = ballState[i] == 0 ? float.NaN : v / (float)Centi);
        }

        var info = header.Manifest.Players.ToDictionary(p => p.ObjectId);
        var players = new ReplayPlayer[header.Players.Count == 0 ? 0 : header.Players.Max(p => p.ObjectId)];
        // Where each player's blocks start in the file; null once a block has been unpacked.
        var blocks = new Dictionary<ReplayPlayer, long?[]>();
        foreach (var p in header.Players)
        {
            int length = p.LastIndex - p.FirstIndex + 1;
            var player = players[p.ObjectId - 1] = Empty(info[p.ObjectId], p.FirstIndex, p.LastIndex, length);
            var starts = blocks[player] = new long?[(length + BlockFrames - 1) / BlockFrames];
            for (int b = 0; b < starts.Length; b++)
            {
                int bytes = r.ReadInt32();
                starts[b] = r.BaseStream.Position;
                r.BaseStream.Position += bytes;
            }
        }

        void Unpack(int index)
        {
            foreach (var (player, starts) in blocks)
            {
                // Someone who has left the pitch keeps the totals of their last frame, so that block is needed too.
                int slot = Math.Min(index, player.LastIndex) - player.FirstIndex;
                if (slot < 0 || starts[slot / BlockFrames] is not { } start)
                {
                    continue;
                }
                starts[slot / BlockFrames] = null;
                int from = slot / BlockFrames * BlockFrames;
                int to = Math.Min(from + BlockFrames, player.X.Length);
                r.BaseStream.Position = start;
                foreach (var column in Columns)
                {
                    ReadValues(r, from, to, (i, v) => column.Set(player, i, v), column.Smooth);
                }
            }
        }

        return new ReplayDataset
        {
            SessionId = header.SessionId, Title = header.Title, Manifest = header.Manifest, FrameCount = n, Period = period, ClockS = clock, Tracked = tracked,
            Ball = ball, BallDetected = Array.ConvertAll(ballState, v => v == 2), Players = players, Coverage = [], Config = AnalyticsConfig.Default,
            Unpack = Unpack,
        };
    }

    private static ReplayPlayer Empty(TrackedPlayer info, int firstIndex, int lastIndex, int length) => new()
    {
        Info = info, FirstIndex = firstIndex, LastIndex = lastIndex, State = new PresenceState[length], X = new float[length], Y = new float[length],
        SpeedMs = new float[length], PeakSpeedMs = new float[length], DistanceM = new float[length], WalkDistanceM = new float[length], JogDistanceM = new float[length], HsrDistanceM = new float[length],
        SprintDistanceM = new float[length], EstimatedDistanceM = new float[length], HsrEfforts = new ushort[length], SprintEfforts = new ushort[length],
        Accels = new ushort[length], Decels = new ushort[length],
        // Only used to prepare a replay, which has already been done.
        Summary = null!, DetectedShare = 0,
    };

    /// <summary>Rounds exactly as <see cref="PulseStream"/> does, so a replay from a file shows the same digits.</summary>
    private static int Whole(double value, int scale) => (int)Math.Round(Math.Round(value, scale == Centi ? 2 : 1) * scale);

    private static int Speed(float ms) => float.IsNaN(ms) ? NoSpeed : Whole(ms, Centi);

    private static float Speed(int stored) => stored == NoSpeed ? float.NaN : stored / (float)Centi;

    private static void WriteValues(BinaryWriter w, int from, int to, Func<int, int> value, bool smooth = false)
    {
        int last = 0, lastChange = 0;
        for (int i = from; i < to; i++)
        {
            int now = value(i);
            int change = now - last;
            w.Write7BitEncodedInt(ZigZag(smooth ? change - lastChange : change));
            (last, lastChange) = (now, change);
        }
    }

    private static void ReadValues(BinaryReader r, int from, int to, Action<int, int> set, bool smooth = false)
    {
        int last = 0, lastChange = 0;
        for (int i = from; i < to; i++)
        {
            int stored = UnZigZag(r.Read7BitEncodedInt());
            lastChange = smooth ? stored + lastChange : stored;
            last += lastChange;
            set(i, last);
        }
    }

    /// <summary>Puts small negative numbers next to small positive ones (0, −1, 1, −2, …), so both fit in one byte.</summary>
    private static int ZigZag(int v) => (v << 1) ^ (v >> 31);

    private static int UnZigZag(int v) => (int)((uint)v >> 1) ^ -(v & 1);
}
