using Microsoft.AspNetCore.SignalR;
using Redline.Api.Contracts;
using Redline.Api.Vests;

namespace Redline.Api.Live;

/// <summary>Ten pretend players in pretend vests, for showing the live screen without hardware. Labelled as simulated on screen.</summary>
public sealed class SimulatedSquad
{
    private const int Players = 10;
    private const double AccuracyM = 1.5;
    private const double MetresPerDegree = 111_195;
    /// <summary>In the sea off Gabon, so it is nobody's street.</summary>
    private static readonly (double Lat, double Lon) Pitch = (-0.5, 6.5);

    private readonly SimulatedPlayer[] _players = [.. Enumerable.Range(1, Players).Select(i => new SimulatedPlayer(i))];
    private long _step;

    /// <summary>What every vest measured in the last second: a batch each, exactly as a real tracker would send it.</summary>
    public IEnumerable<(VestSender Vest, List<PhoneFixDto> Fixes)> NextSecond()
    {
        for (int i = 0; i < _players.Length; i++)
        {
            var fixes = new List<PhoneFixDto>(SimulatedPlayer.RateHz);
            for (int n = 0; n < SimulatedPlayer.RateHz; n++)
            {
                var (x, y) = _players[i].Step();
                fixes.Add(new PhoneFixDto(Pitch.Lat + y / MetresPerDegree, Pitch.Lon + x / (MetresPerDegree * Math.Cos(Pitch.Lat * Math.PI / 180)), AccuracyM, (_step + n) * 1000.0 / SimulatedPlayer.RateHz));
            }
            yield return (new VestSender($"simulated {i + 1}", $"Simulated {i + 1}", i + 1, IsTest: true, Pitch), fixes);
        }
        _step += SimulatedPlayer.RateHz;
    }
}

/// <summary>Moves the simulated vests once a second in every session that has them switched on.</summary>
public sealed class SimulatedVests(LiveSessions sessions, IHubContext<LiveHub> hub) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var session in sessions.Simulating(DateTime.UtcNow))
            {
                foreach (var (vest, fixes) in session.Simulation?.NextSecond() ?? [])
                {
                    await TrackersEndpoints.ShowAsync(session, vest, fixes, hub, stoppingToken);
                }
            }
        }
    }
}
