using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using Redline.Api.Contracts;
using Redline.Api.Auth;

namespace Redline.Api.Pulse;

/// <summary>
/// The Pulse replay hub (brief §8: <c>/hubs/pulse</c>, JoinSession / Play / Pause / Seek / Speed; the server pushes
/// frame batches). Each connection has its own playback. Staff roles only: the role comes from the signed JWT, which the
/// client sends as <c>?access_token=…</c> because browsers can't put headers on a WebSocket.
/// </summary>
public sealed class PulseHub(ReplayLibrary library, PulseSessions sessions) : Hub
{
    public const string Path = "/hubs/pulse";

    /// <summary>Client method that receives <see cref="PulseBatchDto"/>.</summary>
    public const string FramesMethod = "frames";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User is null ? null : CurrentUser.FromPrincipal(Context.User);
        if (user is null || !user.CanReadSquad)
        {
            Context.Abort(); // athletes only see their own data; The Pulse is a squad view
            return;
        }
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        sessions.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>Opens a replay, paused at the first tracked frame, and sends that frame.</summary>
    public async Task<PulseJoinedDto> JoinSession(int sessionId)
    {
        var dataset = await library.GetAsync(sessionId, Context.ConnectionAborted)
            ?? throw new HubException($"There is no replay for session {sessionId}.");
        var playback = new PulsePlayback(dataset);
        sessions.Set(Context.ConnectionId, playback);
        PulseBatchDto first;
        lock (playback.Gate)
        {
            first = PulseStream.JumpTo(playback, 0);
        }
        await Clients.Caller.SendAsync(FramesMethod, first);
        return new PulseJoinedDto(sessionId, dataset.FrameCount, dataset.FrameRateHz);
    }

    /// <summary>Starts playing (from the start again if the replay had ended).</summary>
    public async Task Play()
    {
        var playback = Current();
        PulseBatchDto? restart;
        lock (playback.Gate)
        {
            restart = PulseStream.Play(playback);
        }
        if (restart is not null)
        {
            await Clients.Caller.SendAsync(FramesMethod, restart);
        }
    }

    public Task Pause()
    {
        var playback = Current();
        lock (playback.Gate)
        {
            PulseStream.Pause(playback);
        }
        return Task.CompletedTask;
    }

    /// <summary>Jumps to a point in the replay (seconds of playing time from kick-off).</summary>
    public async Task Seek(double replayTimeS)
    {
        var playback = Current();
        if (double.IsNaN(replayTimeS) || double.IsInfinity(replayTimeS))
        {
            throw new HubException("Seek needs a number of seconds.");
        }
        PulseBatchDto batch;
        lock (playback.Gate)
        {
            batch = PulseStream.Seek(playback, replayTimeS);
        }
        await Clients.Caller.SendAsync(FramesMethod, batch);
    }

    /// <summary>Sets one of the speeds on offer: ¼×, 1×, 4× or 16×.</summary>
    public Task SetSpeed(double speed)
    {
        if (!PulseStream.Speeds.Contains(speed))
        {
            throw new HubException($"Speed must be one of {string.Join(", ", PulseStream.Speeds)}.");
        }
        var playback = Current();
        lock (playback.Gate)
        {
            PulseStream.SetSpeed(playback, speed);
        }
        return Task.CompletedTask;
    }

    private PulsePlayback Current() =>
        sessions.Get(Context.ConnectionId) ?? throw new HubException("Join a replay first (JoinSession).");
}

/// <summary>Ten times a second, pushes each playing viewer the next frames (paced by the real elapsed time) and tells any viewer whose controls changed.</summary>
public sealed class PulseTicker(PulseSessions sessions, IHubContext<PulseHub> hub, ILogger<PulseTicker> log) : BackgroundService
{
    /// <summary>After a stall (e.g. a debugger pause), don't jump more than half a second of wall time.</summary>
    private const double MaxElapsedS = 0.5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(PulseStream.TickS));
        var clock = Stopwatch.StartNew();
        double last = 0;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            double now = clock.Elapsed.TotalSeconds;
            double elapsed = Math.Min(now - last, MaxElapsedS);
            last = now;
            foreach (var (connectionId, playback) in sessions.All)
            {
                // Everyone gets their own batch at the same time. One slow connection only slows its own picture.
                if (playback.Sending.IsCompleted)
                {
                    playback.Sending = SendNextAsync(connectionId, playback, elapsed, stoppingToken);
                }
            }
        }
    }

    private async Task SendNextAsync(string connectionId, PulsePlayback playback, double elapsedS, CancellationToken ct)
    {
        try
        {
            PulseBatchDto? batch;
            lock (playback.Gate)
            {
                batch = PulseStream.Tick(playback, elapsedS);
            }
            if (batch is not null)
            {
                await hub.Clients.Client(connectionId).SendAsync(PulseHub.FramesMethod, batch, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not send Pulse frames to {ConnectionId}.", connectionId);
        }
    }
}
