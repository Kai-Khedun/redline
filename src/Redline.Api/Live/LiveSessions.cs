using System.Collections.Concurrent;
using System.Security.Cryptography;
using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Api.Contracts;

namespace Redline.Api.Live;

/// <summary>
/// Live sessions, in memory only: when one ends, expires or the server stops, everything about it is gone. A phone's
/// latitude and longitude are turned into metres from its session's centre as they arrive, and never logged or passed on.
/// The one place kept is that centre (where the first phone started), until the last phone leaves or the session ends.
/// </summary>
public sealed class LiveSessions
{
    private const string CodeLetters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // no 0/O, 1/I/L: easy to read out and type
    private const int CodeLength = 6;
    private const int MaxSessions = 20;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(3);

    private readonly ConcurrentDictionary<string, LiveSession> _sessions = new();

    /// <summary>Opens a session, or null when too many are open.</summary>
    public LiveSession? Open(DateTime nowUtc)
    {
        RemoveExpired(nowUtc);
        if (_sessions.Count >= MaxSessions)
        {
            return null;
        }
        var session = new LiveSession(RandomNumberGenerator.GetString(CodeLetters, CodeLength), nowUtc + Lifetime);
        return _sessions.TryAdd(session.Code, session) ? session : null;
    }

    public LiveSession? Find(string? code, DateTime nowUtc) =>
        code is not null && _sessions.TryGetValue(code.Trim().ToUpperInvariant(), out var session) && session.ExpiresUtc > nowUtc ? session : null;

    /// <summary>Forgets every session that has run its time, and returns them so their phones can be told.</summary>
    public IReadOnlyList<LiveSession> RemoveExpired(DateTime nowUtc) =>
        [.. _sessions.Values.Where(s => s.ExpiresUtc <= nowUtc).Where(s => _sessions.TryRemove(s.Code, out _))];

    public bool Close(string code) => _sessions.TryRemove(code.Trim().ToUpperInvariant(), out _);
}

/// <summary>One live session and its runners.</summary>
public sealed class LiveSession(string code, DateTime expiresUtc)
{
    private const int MaxRunners = 12;
    private const int Colours = 8;
    private const int MaxFixes = 3 * 3600;
    private const int MaxNameLength = 20;
    private const double MinFixGapS = 0.2;
    /// <summary>Someone joining from further away than this starts from the centre instead of off the edge of the world.</summary>
    private const double SamePlaceM = 500;
    private const int SpeedPoints = 3;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Runner> _runners = [];
    private (double Lat, double Lon)? _centre;
    private int _nextId = 1;

    public string Code { get; } = code;
    public DateTime ExpiresUtc { get; } = expiresUtc;
    /// <summary>SignalR group of the big screens watching.</summary>
    public string Watchers => $"live-watch-{Code}";
    /// <summary>SignalR group of the phones taking part.</summary>
    public string Phones => $"live-phones-{Code}";

    private sealed class Runner(int id, string name, bool isTest)
    {
        public int Id { get; } = id;
        public string Name { get; } = name;
        public bool IsTest { get; } = isTest;
        public (double Lat, double Lon)? Origin { get; set; }
        public double StartMs { get; set; }
        public List<LocalFix> Fixes { get; } = [];
    }

    /// <summary>Adds a phone, or returns null when the session is full.</summary>
    public LiveRunnerDto? Join(string connectionId, string? name, bool isTest)
    {
        // Letters, digits, spaces, dots, hyphens and apostrophes only: the name goes on a big screen.
        string clean = new string([.. (name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '\'')]).Trim();
        clean = clean.Length == 0 ? "Runner" : clean.Length > MaxNameLength ? clean[..MaxNameLength] : clean;
        lock (_gate)
        {
            if (_runners.Count >= MaxRunners)
            {
                return null;
            }
            var runner = new Runner(_nextId++, clean, isTest);
            _runners[connectionId] = runner;
            return ToDto(runner);
        }
    }

    /// <summary>The runner's new state after a position, or null when the position is unusable or too soon after the last.</summary>
    public LiveRunnerDto? Move(string connectionId, double lat, double lon, double accuracyM, double timeMs)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || !double.IsFinite(accuracyM) || !double.IsFinite(timeMs) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180
            || accuracyM is < 0 or > AnalyticsDefaults.GpsMaxErrorM)
        {
            return null;
        }
        lock (_gate)
        {
            if (!_runners.TryGetValue(connectionId, out var runner) || runner.Fixes.Count >= MaxFixes)
            {
                return null;
            }
            if (runner.Origin is null)
            {
                _centre ??= (lat, lon);
                var (dx, dy) = GpsRun.ToMetres(_centre.Value.Lat, _centre.Value.Lon, lat, lon);
                runner.Origin = Math.Sqrt(dx * dx + dy * dy) <= SamePlaceM ? _centre : (lat, lon);
                runner.StartMs = timeMs;
            }
            double timeS = (timeMs - runner.StartMs) / 1000;
            if (runner.Fixes.Count > 0 && timeS - runner.Fixes[^1].TimeS < MinFixGapS)
            {
                return null;
            }
            var (x, y) = GpsRun.ToMetres(runner.Origin!.Value.Lat, runner.Origin.Value.Lon, lat, lon);
            runner.Fixes.Add(new LocalFix(timeS, x, y, accuracyM));
            return ToDto(runner);
        }
    }

    /// <summary>Whether a place on Earth is still remembered (for the tests that check it isn't).</summary>
    public bool KnowsAPlace { get { lock (_gate) { return _centre is not null || _runners.Values.Any(r => r.Origin is not null); } } }

    /// <summary>Everyone taking part now, for a screen that has just opened.</summary>
    public IReadOnlyList<LiveRunnerDto> Everyone()
    {
        lock (_gate)
        {
            return [.. _runners.Values.Select(ToDto)];
        }
    }

    /// <summary>Forgets a phone and everything it sent. Returns the runner's id, if it had one.</summary>
    public int? Leave(string connectionId)
    {
        lock (_gate)
        {
            int? id = _runners.Remove(connectionId, out var runner) ? runner.Id : null;
            if (_runners.Count == 0)
            {
                _centre = null;
            }
            return id;
        }
    }

    private static LiveRunnerDto ToDto(Runner r)
    {
        var run = GpsRun.FromFixes(r.Fixes);
        // The newest smoothed points: a phone's single-second speed jumps about too much to show.
        var recent = run.Path.TakeLast(SpeedPoints).ToList();
        double? kmh = recent.Count == SpeedPoints ? recent.Average(p => p.SpeedMs) * AnalyticsDefaults.KmhPerMs : null;
        var last = run.Path.Count > 0 ? run.Path[^1] : default;
        return new LiveRunnerDto(r.Id, r.Name, (r.Id - 1) % Colours, Math.Round(last.X, 2), Math.Round(last.Y, 2), r.Fixes.Count > 0 ? r.Fixes[^1].AccuracyM : null,
            kmh is { } v ? Math.Round(v, 1) : null, Math.Round(run.DistanceM), run.FastestMs is { } f ? Math.Round(f * AnalyticsDefaults.KmhPerMs, 1) : null, Math.Round(run.DurationS), r.IsTest);
    }
}
