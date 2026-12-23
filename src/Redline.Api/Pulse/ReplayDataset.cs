using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Pulse;

/// <summary>Where a player is in one replay frame.</summary>
public enum PresenceState : byte
{
    /// <summary>Not on the pitch, or no tracking in this frame.</summary>
    Absent,
    /// <summary>Seen by the camera.</summary>
    Detected,
    /// <summary>Off camera: the source extrapolated the position.</summary>
    Extrapolated,
}

/// <summary>
/// One player's replay data: positions for every frame between their first and last appearance, plus the running
/// meter values from <see cref="ExternalLoad.Timeline"/> (kept as float/ushort so a whole match fits in a few tens of MB).
/// </summary>
public sealed class ReplayPlayer
{
    public required TrackedPlayer Info { get; init; }
    /// <summary>First replay index the player appears in.</summary>
    public required int FirstIndex { get; init; }
    /// <summary>Last replay index the player appears in.</summary>
    public required int LastIndex { get; init; }
    public required float[] X { get; init; }
    public required float[] Y { get; init; }
    public required PresenceState[] State { get; init; }
    public required float[] SpeedMs { get; init; }
    public required float[] DistanceM { get; init; }
    public required float[] HsrDistanceM { get; init; }
    public required float[] SprintDistanceM { get; init; }
    /// <summary>Running peak speed (camera-seen seconds only); NaN until there is one.</summary>
    public required float[] PeakSpeedMs { get; init; }
    /// <summary>Running distance from intervals with an extrapolated (off-camera) end point.</summary>
    public required float[] EstimatedDistanceM { get; init; }
    /// <summary>Whether each speed rests only on camera-seen positions (the engine's rule for peak speed).</summary>
    public required bool[] SpeedSeen { get; init; }
    public required ushort[] HsrEfforts { get; init; }
    public required ushort[] SprintEfforts { get; init; }
    public required ushort[] Accels { get; init; }
    public required ushort[] Decels { get; init; }
    /// <summary>The post-session summary over the whole replay (brief §4.3 AC: live meters must end on these).</summary>
    public required ExternalLoadResult Summary { get; init; }
    /// <summary>Share of the player's tracked positions the camera actually saw (0–1).</summary>
    public required double DetectedShare { get; init; }

    /// <summary>Offset into the per-player arrays for a replay index, or −1 outside the player's span.</summary>
    public int Slot(int index) => index < FirstIndex || index > LastIndex ? -1 : index - FirstIndex;
}

/// <summary>A notable moment to jump to.</summary>
/// <param name="Index">Replay index to jump to.</param>
/// <param name="Kind">"kick-off", "second-half" or "sprint".</param>
/// <param name="Label">What to show in the list.</param>
/// <param name="ObjectId">The player involved, for sprints.</param>
public sealed record ReplayEvent(int Index, string Kind, string Label, int? ObjectId);

/// <summary>
/// A tracking dataset prepared for replay. The replay timeline joins the two periods and drops half-time:
/// replay index i is i / FrameRateHz seconds of playing time. Frames without tracking (broadcast cut-aways) are gaps.
/// </summary>
public sealed class ReplayDataset
{
    /// <summary>
    /// The two halves are joined end to end in replay time; this gap in sample time makes the engine treat half-time as
    /// a break in tracking, so no distance or effort can span it.
    /// </summary>
    private const double HalfTimeBreakS = 1;

    /// <summary>How many of the fastest sprints become "jump to" events.</summary>
    private const int SprintEventCount = 8;

    /// <summary>Jump this many seconds before a sprint starts, so the viewer sees the build-up.</summary>
    private const double SprintLeadS = 3;

    /// <summary>How far into a sprint to look for its top speed (s).</summary>
    private const double SprintSearchS = 4;

    public required int SessionId { get; init; }
    public required string Title { get; init; }
    public required TrackingManifest Manifest { get; init; }
    public required int FrameCount { get; init; }
    public required int[] Period { get; init; }
    /// <summary>
    /// Makes sure the players' values at a replay index are there. Only a replay read from a <see cref="ReplayFile"/> has
    /// this: it unpacks a minute at a time. On the server everything is ready from the start.
    /// </summary>
    public Action<int>? Unpack { get; init; }
    public required double[] ClockS { get; init; }
    public required bool[] Tracked { get; init; }
    /// <summary>Ball x, y, z per frame (NaN when unknown).</summary>
    public required float[] Ball { get; init; }
    public required bool[] BallDetected { get; init; }
    /// <summary>Players by object id − 1.</summary>
    public required ReplayPlayer[] Players { get; init; }
    public required IReadOnlyList<(int Start, int End)> Coverage { get; init; }
    /// <summary>Moments to jump to; filled in once the players' meters exist.</summary>
    public IReadOnlyList<ReplayEvent> Events { get; private set; } = [];
    public required AnalyticsConfig Config { get; init; }

    public double FrameRateHz => Manifest.FrameRateHz;

    /// <summary>First tracked index ≥ <paramref name="index"/>, or −1 if there is none.</summary>
    public int NextTracked(int index)
    {
        for (int i = Math.Max(0, index); i < FrameCount; i++)
        {
            if (Tracked[i])
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Last tracked index ≤ <paramref name="index"/>, or −1 if there is none.</summary>
    public int PreviousTracked(int index)
    {
        for (int i = Math.Min(FrameCount - 1, index); i >= 0; i--)
        {
            if (Tracked[i])
            {
                return i;
            }
        }
        return -1;
    }

    public int LastTrackedIndex => PreviousTracked(FrameCount - 1);

    /// <summary>Builds the replay from normalised tracking: positions, then each player's meters with the analytics engine.</summary>
    public static ReplayDataset Build(int sessionId, string title, NormalisedTracking tracking, AnalyticsConfig config)
    {
        var m = tracking.Manifest;
        var offsets = new Dictionary<int, int>();
        int frameCount = 0;
        var period = new List<int>();
        var clock = new List<double>();
        foreach (var p in m.Periods.OrderBy(p => p.Period))
        {
            offsets[p.Period] = frameCount - p.StartFrame;
            int length = p.EndFrame - p.StartFrame + 1;
            for (int i = 0; i < length; i++)
            {
                period.Add(p.Period);
                clock.Add(p.StartClockS + i / m.FrameRateHz);
            }
            frameCount += length;
        }

        int Index(TrackingFrame f) => f.Frame + offsets[f.Period];
        var frames = tracking.Frames.Where(f => offsets.ContainsKey(f.Period) && Index(f) >= 0 && Index(f) < frameCount).ToList();

        var tracked = new bool[frameCount];
        var ball = Enumerable.Repeat(float.NaN, frameCount * 3).ToArray();
        var ballDetected = new bool[frameCount];
        var first = new Dictionary<int, int>();
        var last = new Dictionary<int, int>();
        foreach (var f in frames)
        {
            int i = Index(f);
            tracked[i] = true;
            if (f.Ball is { } b)
            {
                ball[i * 3] = (float)b.XM;
                ball[i * 3 + 1] = (float)b.YM;
                ball[i * 3 + 2] = (float)(b.ZM ?? 0);
                ballDetected[i] = b.IsDetected;
            }
            foreach (var p in f.Players)
            {
                first[p.ObjectId] = Math.Min(first.GetValueOrDefault(p.ObjectId, int.MaxValue), i);
                last[p.ObjectId] = Math.Max(last.GetValueOrDefault(p.ObjectId, int.MinValue), i);
            }
        }

        // Positions per player over their span.
        var spans = m.Players.Where(p => first.ContainsKey(p.ObjectId))
            .ToDictionary(p => p.ObjectId, p => (Info: p, X: new float[last[p.ObjectId] - first[p.ObjectId] + 1], Y: new float[last[p.ObjectId] - first[p.ObjectId] + 1], State: new PresenceState[last[p.ObjectId] - first[p.ObjectId] + 1]));
        foreach (var f in frames)
        {
            int i = Index(f);
            foreach (var p in f.Players)
            {
                if (spans.TryGetValue(p.ObjectId, out var span))
                {
                    int slot = i - first[p.ObjectId];
                    span.X[slot] = (float)p.XM;
                    span.Y[slot] = (float)p.YM;
                    span.State[slot] = p.IsDetected ? PresenceState.Detected : PresenceState.Extrapolated;
                }
            }
        }

        var players = new ReplayPlayer[m.Players.Count == 0 ? 0 : m.Players.Max(p => p.ObjectId)];
        foreach (var (objectId, span) in spans)
        {
            int start = first[objectId];
            var samples = new List<PositionSample>(span.X.Length);
            for (int s = 0; s < span.X.Length; s++)
            {
                bool present = span.State[s] != PresenceState.Absent;
                double timeS = (start + s) / m.FrameRateHz + (period[start + s] - 1) * HalfTimeBreakS;
                samples.Add(new PositionSample(timeS, present ? span.X[s] : null, present ? span.Y[s] : null,
                    Estimated: span.State[s] == PresenceState.Extrapolated));
            }
            var timeline = ExternalLoad.Timeline(samples, m.FrameRateHz, config);
            int seen = span.State.Count(s => s != PresenceState.Absent);
            players[objectId - 1] = new ReplayPlayer
            {
                Info = span.Info,
                FirstIndex = start,
                LastIndex = last[objectId],
                X = span.X,
                Y = span.Y,
                State = span.State,
                SpeedMs = [.. timeline.SpeedMs.Select(v => v is { } speed ? (float)speed : float.NaN)],
                DistanceM = [.. timeline.DistanceM.Select(v => (float)v)],
                HsrDistanceM = [.. timeline.HsrDistanceM.Select(v => (float)v)],
                SprintDistanceM = [.. timeline.SprintDistanceM.Select(v => (float)v)],
                PeakSpeedMs = [.. timeline.MaxSpeedMs.Select(v => v is { } peak ? (float)peak : float.NaN)],
                EstimatedDistanceM = [.. timeline.EstimatedDistanceM.Select(v => (float)v)],
                SpeedSeen = timeline.SpeedSeen,
                HsrEfforts = [.. timeline.HsrEfforts.Select(v => (ushort)v)],
                SprintEfforts = [.. timeline.SprintEfforts.Select(v => (ushort)v)],
                Accels = [.. timeline.Accels.Select(v => (ushort)v)],
                Decels = [.. timeline.Decels.Select(v => (ushort)v)],
                Summary = ExternalLoad.FromPositions(samples, m.FrameRateHz, config),
                DetectedShare = seen == 0 ? 0 : span.State.Count(s => s == PresenceState.Detected) / (double)seen,
            };
        }

        var dataset = new ReplayDataset
        {
            SessionId = sessionId,
            Title = title,
            Manifest = m,
            FrameCount = frameCount,
            Period = [.. period],
            ClockS = [.. clock],
            Tracked = tracked,
            Ball = ball,
            BallDetected = ballDetected,
            Players = players,
            Coverage = Runs(tracked),
            Config = config,
        };
        dataset.Events = FindEvents(dataset);
        return dataset;
    }

    /// <summary>Kick-off, the second half, and the fastest sprints (jump in a few seconds before each).</summary>
    private static List<ReplayEvent> FindEvents(ReplayDataset d)
    {
        var events = new List<ReplayEvent>();
        foreach (var group in d.Period.Select((p, i) => (p, i)).GroupBy(x => x.p))
        {
            int start = d.NextTracked(group.First().i);
            if (start >= 0)
            {
                events.Add(new ReplayEvent(start, group.Key == 1 ? "kick-off" : "second-half", group.Key == 1 ? "Kick-off" : "Second half", null));
            }
        }

        // A sprint's speed is reported like peak speed: the best mean over 1 s of positions the camera saw. Sprints the
        // camera never saw for a full second get no label (extrapolated runs read up to 36 km/h on this data).
        int dwell = (int)Math.Ceiling(d.Config.SprintMinDwellS * d.FrameRateHz - 1e-9);
        int peakWindow = Math.Max(1, (int)Math.Round(d.Config.PeakSpeedWindowS * d.FrameRateHz));
        int lookAhead = (int)Math.Round(SprintSearchS * d.FrameRateHz);
        var sprints = new List<(int Index, double PeakMs, ReplayPlayer Player)>();
        foreach (var player in d.Players.Where(p => p is not null))
        {
            for (int s = 1; s < player.SprintEfforts.Length; s++)
            {
                if (player.SprintEfforts[s] > player.SprintEfforts[s - 1])
                {
                    // The effort is counted once it has lasted the dwell; it started `dwell` samples earlier.
                    double seen = BestSeenMean(player, Math.Max(0, s - dwell), lookAhead, peakWindow);
                    if (seen > 0)
                    {
                        sprints.Add((player.FirstIndex + s, seen, player));
                    }
                }
            }
        }
        // Fastest first, one per player (their best camera-seen sprint), so the list shows different players.
        var picked = sprints.OrderByDescending(s => s.PeakMs).DistinctBy(s => s.Player).Take(SprintEventCount).ToList();
        foreach (var (index, peakMs, player) in picked.OrderBy(s => s.Index))
        {
            int jump = d.NextTracked(Math.Max(0, index - (int)Math.Round(SprintLeadS * d.FrameRateHz)));
            events.Add(new ReplayEvent(jump, "sprint", $"Sprint: {player.Info.DisplayName}, {peakMs * AnalyticsDefaults.KmhPerMs:0.0} km/h", player.Info.ObjectId));
        }
        return [.. events.OrderBy(e => e.Index)];
    }

    /// <summary>
    /// Highest mean of <paramref name="window"/> consecutive camera-seen speeds (the engine's peak-speed rule), within
    /// <paramref name="length"/> samples from <paramref name="start"/>; 0 if there is no such window.
    /// </summary>
    private static double BestSeenMean(ReplayPlayer player, int start, int length, int window)
    {
        double best = 0;
        for (int i = start; i + window <= Math.Min(player.SpeedMs.Length, start + length); i++)
        {
            double sum = 0;
            int k = 0;
            for (; k < window && !float.IsNaN(player.SpeedMs[i + k]) && player.SpeedSeen[i + k]; k++)
            {
                sum += player.SpeedMs[i + k];
            }
            if (k == window)
            {
                best = Math.Max(best, sum / window);
            }
        }
        return best;
    }

    /// <summary>Runs of consecutive true values as (start, end) inclusive.</summary>
    private static List<(int Start, int End)> Runs(bool[] values)
    {
        var runs = new List<(int, int)>();
        int start = -1;
        for (int i = 0; i <= values.Length; i++)
        {
            bool on = i < values.Length && values[i];
            if (on && start < 0)
            {
                start = i;
            }
            else if (!on && start >= 0)
            {
                runs.Add((start, i - 1));
                start = -1;
            }
        }
        return runs;
    }
}
