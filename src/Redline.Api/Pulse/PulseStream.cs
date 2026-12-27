using System.Collections.Concurrent;
using Redline.Api.Contracts;

namespace Redline.Api.Pulse;

/// <summary>One viewer's playback position. Guard every read and write with <see cref="Gate"/>.</summary>
public sealed class PulsePlayback(ReplayDataset dataset)
{
    public ReplayDataset Dataset { get; } = dataset;
    /// <summary>Playback position in replay frames (fractional between ticks).</summary>
    public double Position { get; set; }
    /// <summary>Last replay frame sent to the viewer.</summary>
    public int LastSent { get; set; } = -1;
    public double Speed { get; set; } = 1;
    public bool Playing { get; set; }
    /// <summary>Play, pause or speed changed and the viewer's page hasn't been told yet. The ticker tells it.</summary>
    public bool ControlsChanged { get; set; }
    /// <summary>Batches sent since the last one with meters.</summary>
    public int BatchesSinceMeters { get; set; }
    /// <summary>The batch on its way to the viewer. While a slow connection is still receiving one, it gets no new one.</summary>
    public Task Sending { get; set; } = Task.CompletedTask;
    public object Gate { get; } = new();
}

/// <summary>Playback state per SignalR connection.</summary>
public sealed class PulseSessions
{
    private readonly ConcurrentDictionary<string, PulsePlayback> _byConnection = new();

    public void Set(string connectionId, PulsePlayback playback) => _byConnection[connectionId] = playback;

    public PulsePlayback? Get(string connectionId) => _byConnection.GetValueOrDefault(connectionId);

    public void Remove(string connectionId) => _byConnection.TryRemove(connectionId, out _);

    public IEnumerable<KeyValuePair<string, PulsePlayback>> All => _byConnection;
}

/// <summary>
/// Turns a playback position into frame batches (brief §4.3: replay at 10 Hz over SignalR; the browser interpolates
/// to 60 fps). Broadcast cut-aways are skipped in one step and reported, rather than played as dead air.
/// </summary>
public static class PulseStream
{
    /// <summary>The server pushes a batch every 100 ms (10 Hz).</summary>
    public const double TickS = 0.1;

    /// <summary>Every third batch carries the meters: about three times a second, as often as the page shows them.</summary>
    public const int BatchesPerMeters = 3;

    /// <summary>Playback speeds on offer: slow motion for the moments, then 1×/4×/16× (brief §4.3).</summary>
    public static readonly IReadOnlyList<double> Speeds = [0.25, 1, 4, 16];

    /// <summary>Upper bound on frames per batch, so a slow tick can't produce a huge message.</summary>
    public const int MaxFramesPerBatch = 64;

    /// <summary>Starts playing. If the replay had ended it starts again, and the batch to show at once is returned.</summary>
    public static PulseBatchDto? Play(PulsePlayback p)
    {
        var restart = p.LastSent >= p.Dataset.LastTrackedIndex ? JumpTo(p, 0) : null;
        p.Playing = true;
        p.ControlsChanged = true;
        return restart is null ? null : restart with { Playing = true };
    }

    public static void Pause(PulsePlayback p)
    {
        p.Playing = false;
        p.ControlsChanged = true;
    }

    /// <summary>Jumps to a point in the replay (seconds of playing time from kick-off).</summary>
    public static PulseBatchDto Seek(PulsePlayback p, double replayTimeS) => JumpTo(p, (int)Math.Round(replayTimeS * p.Dataset.FrameRateHz));

    /// <summary>Sets one of <see cref="Speeds"/>.</summary>
    public static void SetSpeed(PulsePlayback p, double speed)
    {
        p.Speed = speed;
        p.ControlsChanged = true;
    }

    /// <summary>Moves to the nearest tracked frame at or after <paramref name="index"/> and returns a reset batch.</summary>
    public static PulseBatchDto JumpTo(PulsePlayback p, int index)
    {
        var d = p.Dataset;
        int target = d.NextTracked(Math.Clamp(index, 0, d.FrameCount - 1));
        if (target < 0)
        {
            target = d.LastTrackedIndex;
        }
        p.Position = target;
        p.LastSent = target;
        bool ended = target >= d.LastTrackedIndex;
        if (ended)
        {
            p.Playing = false;
        }
        return Batch(p, [target], reset: true, ended, cutaway: null);
    }

    /// <summary>Advances playback by <paramref name="elapsedS"/> seconds of wall time at the current speed.</summary>
    public static PulseBatchDto Advance(PulsePlayback p, double elapsedS)
    {
        var d = p.Dataset;
        int lastTracked = d.LastTrackedIndex;
        if (p.LastSent >= lastTracked)
        {
            p.Playing = false;
            return Batch(p, [], reset: false, ended: true, cutaway: null);
        }

        p.Position = Math.Max(p.Position, p.LastSent) + p.Speed * d.FrameRateHz * elapsedS;
        int end = Math.Min(d.FrameCount - 1, (int)Math.Floor(p.Position));
        var frames = new List<int>();
        for (int i = p.LastSent + 1; i <= end && frames.Count < MaxFramesPerBatch; i++)
        {
            if (d.Tracked[i])
            {
                frames.Add(i);
            }
        }

        PulseCutawayDto? cutaway = null;
        if (frames.Count == 0)
        {
            // Inside a cut-away: skip straight to the next tracked frame instead of showing an empty pitch.
            int next = d.NextTracked(p.LastSent + 1);
            if (next > end)
            {
                cutaway = new PulseCutawayDto(p.LastSent + 1, next - 1, Math.Round((next - p.LastSent - 1) / d.FrameRateHz, 1));
                p.Position = next;
                frames.Add(next);
            }
            else
            {
                return Batch(p, [], reset: false, ended: false, cutaway: null); // less than one frame has passed
            }
        }
        else if (frames.Count == MaxFramesPerBatch)
        {
            p.Position = frames[^1]; // don't let the clock run ahead of what was sent
        }
        else
        {
            // A short gap inside this tick's window (frames not consecutive): report it so the browser doesn't
            // interpolate a straight line across it.
            int previous = p.LastSent;
            foreach (int i in frames)
            {
                if (i - previous > 1 && cutaway is null)
                {
                    cutaway = new PulseCutawayDto(previous + 1, i - 1, Math.Round((i - previous - 1) / d.FrameRateHz, 1));
                }
                previous = i;
            }
        }

        p.LastSent = frames[^1];
        bool ended = p.LastSent >= lastTracked;
        if (ended)
        {
            p.Playing = false;
        }
        return Batch(p, frames, reset: false, ended, cutaway);
    }

    /// <summary>
    /// The batch to send this viewer on this tick, or null for none. While playing, that is the next frames. A change of
    /// controls is always sent, also when there are no frames to go with it: a paused replay has none, and without this
    /// the page would never learn that it had paused.
    /// </summary>
    public static PulseBatchDto? Tick(PulsePlayback p, double elapsedS)
    {
        if (!p.Playing && !p.ControlsChanged)
        {
            return null;
        }
        var batch = p.Playing
            ? Advance(p, elapsedS)
            : Batch(p, [], reset: false, ended: p.LastSent >= p.Dataset.LastTrackedIndex, cutaway: null);
        if (batch.Frames.Count == 0 && !batch.Ended && !p.ControlsChanged)
        {
            return null; // less than one frame has passed
        }
        p.ControlsChanged = false;
        return batch;
    }

    /// <summary>Every player who has appeared by <paramref name="index"/>, with their running meters at that frame.</summary>
    public static IReadOnlyList<PulseMeterDto> Meters(ReplayDataset d, int index)
    {
        d.Unpack?.Invoke(index);
        var meters = new List<PulseMeterDto>();
        foreach (var player in d.Players)
        {
            if (player is null || index < player.FirstIndex)
            {
                continue;
            }
            int slot = Math.Min(index, player.LastIndex) - player.FirstIndex;
            bool onPitch = index <= player.LastIndex && player.State[slot] != PresenceState.Absent;
            float speed = player.SpeedMs[slot];
            meters.Add(new PulseMeterDto(
                player.Info.ObjectId,
                onPitch,
                onPitch && player.State[slot] == PresenceState.Extrapolated,
                Math.Round(player.DistanceM[slot], 1),
                Math.Round(player.HsrDistanceM[slot], 1),
                Math.Round(player.SprintDistanceM[slot], 1),
                player.HsrEfforts[slot],
                player.SprintEfforts[slot],
                player.Accels[slot],
                player.Decels[slot],
                onPitch && !float.IsNaN(speed) ? Math.Round(speed, 2) : null,
                float.IsNaN(player.PeakSpeedMs[slot]) ? null : Math.Round(player.PeakSpeedMs[slot], 2),
                Math.Round(player.EstimatedDistanceM[slot], 1),
                Math.Round(player.WalkDistanceM[slot], 1),
                Math.Round(player.JogDistanceM[slot], 1)));
        }
        return meters;
    }

    /// <summary>Numbers per player in <see cref="PulseFrameDto.P"/>.</summary>
    public const int PlayerStride = 5;

    /// <summary>One frame, packed (see <see cref="PulseFrameDto"/>).</summary>
    public static PulseFrameDto Frame(ReplayDataset d, int index)
    {
        d.Unpack?.Invoke(index);
        double[]? ball = float.IsNaN(d.Ball[index * 3])
            ? null
            : [Math.Round(d.Ball[index * 3], 2), Math.Round(d.Ball[index * 3 + 1], 2), Math.Round(d.Ball[index * 3 + 2], 2), d.BallDetected[index] ? 1 : 0];
        var players = new List<double>(PlayerStride * 22);
        foreach (var player in d.Players)
        {
            int slot = player?.Slot(index) ?? -1;
            if (slot < 0 || player!.State[slot] == PresenceState.Absent)
            {
                continue;
            }
            players.Add(player.Info.ObjectId);
            players.Add(Math.Round(player.X[slot], 2));
            players.Add(Math.Round(player.Y[slot], 2));
            players.Add(player.State[slot] == PresenceState.Detected ? 1 : 0);
            players.Add(float.IsNaN(player.SpeedMs[slot]) ? -1 : Math.Round(player.SpeedMs[slot], 2));
        }
        return new PulseFrameDto(index, ball, [.. players]);
    }

    private static PulseBatchDto Batch(PulsePlayback p, List<int> frames, bool reset, bool ended, PulseCutawayDto? cutaway)
    {
        var d = p.Dataset;
        int index = Math.Max(0, p.LastSent);
        p.BatchesSinceMeters++;
        bool withMeters = reset || ended || p.ControlsChanged || p.BatchesSinceMeters >= BatchesPerMeters;
        if (withMeters)
        {
            p.BatchesSinceMeters = 0;
        }
        return new PulseBatchDto(
            index,
            Math.Round(d.ClockS[index], 1),
            d.Period[index],
            p.Playing,
            p.Speed,
            ended,
            reset,
            [.. frames.Select(i => Frame(d, i))],
            withMeters ? Meters(d, index) : null,
            cutaway);
    }
}
