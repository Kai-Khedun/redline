using System.Collections.Concurrent;
using System.Security.Cryptography;
using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Api.Contracts;

namespace Redline.Api.Live;

/// <summary>
/// Live sessions, in memory only: when one ends, expires or the server stops, everything about it is gone. A phone's
/// latitude and longitude are turned into metres from its session's centre as they arrive, and never logged or passed on.
/// The one place kept is that centre (where the first phone started), until the last phone leaves or the session ends. A
/// phone that leaves is forgotten at once; one whose connection drops is kept for two minutes, in case it comes back. Of
/// each route only the last few seconds are kept, because the totals don't need more (see <see cref="LiveRun"/>).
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

    /// <summary>Forgets every phone whose connection dropped and never came back, and returns them so the screens can be told.</summary>
    public IReadOnlyList<(LiveSession Session, int RunnerId)> RemoveLost(DateTime nowUtc) =>
        [.. _sessions.Values.SelectMany(s => s.RemoveLost(nowUtc).Select(id => (s, id)))];

    /// <summary>Sessions whose staff let the club's trackers in.</summary>
    public IReadOnlyList<LiveSession> TakingTrackers(DateTime nowUtc) => [.. _sessions.Values.Where(s => s.TakesTrackers && s.ExpiresUtc > nowUtc)];

    /// <summary>Sessions with simulated vests running.</summary>
    public IReadOnlyList<LiveSession> Simulating(DateTime nowUtc) => [.. _sessions.Values.Where(s => s.Simulation is not null && s.ExpiresUtc > nowUtc)];

    public bool Close(string code) => _sessions.TryRemove(code.Trim().ToUpperInvariant(), out _);
}

/// <summary>A vest or tracker that sends its positions in batches.</summary>
/// <param name="Key">Tells vests apart within a session.</param>
/// <param name="Number">Drawn on the dot: names would cover each other with a squad on the pitch.</param>
/// <param name="Origin">Where its metres are counted from; null: the session's own centre.</param>
public sealed record VestSender(string Key, string Name, int Number, bool IsTest, (double Lat, double Lon)? Origin = null);

/// <summary>One live session and its runners.</summary>
public sealed class LiveSession(string code, DateTime expiresUtc)
{
    private const int MaxRunners = 30;
    private const int Colours = 8;
    private const int MaxFixes = 2 * 3 * 3600; // three hours at two a second
    private const int MaxNameLength = 20;
    private const double MinFixGapS = 0.2;
    /// <summary>A vest measures ten times a second, but two positions a second are enough to watch and don't flood the screens.</summary>
    private const double MinVestGapS = 0.45;
    /// <summary>Someone joining from further away than this starts from the centre instead of off the edge of the world.</summary>
    private const double SamePlaceM = 500;
    private const int ResumeKeyBytes = 16;
    /// <summary>How long a runner whose connection dropped is kept. A phone saves up its positions for just as long.</summary>
    public static readonly TimeSpan WaitForReturn = TimeSpan.FromMinutes(2);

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
    /// <summary>Staff let the club's own trackers into this session. Until then their positions are thrown away.</summary>
    public bool TakesTrackers { get; set; }
    /// <summary>The simulated vests, while they are switched on.</summary>
    public SimulatedSquad? Simulation { get; set; }

    private sealed class Runner(int id, string name, bool isTest, string resumeKey, int? number = null)
    {
        /// <summary>Only vests and trackers have a number.</summary>
        public int? Number { get; } = number;
        public bool IsVest => Number is not null;
        /// <summary>Vests only: when the last batch arrived. They have no connection that could drop.</summary>
        public DateTime HeardUtc { get; set; }
        public string ResumeKey { get; } = resumeKey;
        /// <summary>When the connection dropped, or null while there is one.</summary>
        public DateTime? LostUtc { get; set; }
        public int Id { get; } = id;
        public string Name { get; } = name;
        public bool IsTest { get; } = isTest;
        public (double Lat, double Lon)? Origin { get; set; }
        public double StartMs { get; set; }
        public LiveRun Run { get; } = new();
        public int FixCount { get; set; }
        public double LastFixS { get; set; }
        public double? LastAccuracyM { get; set; }
    }

    /// <summary>Adds a phone, or returns null when the session is full.</summary>
    public LiveJoinedDto? Join(string connectionId, string? name, bool isTest)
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
            var runner = new Runner(_nextId++, clean, isTest, RandomNumberGenerator.GetHexString(ResumeKeyBytes * 2));
            _runners[connectionId] = runner;
            return new LiveJoinedDto(ToDto(runner), runner.ResumeKey);
        }
    }

    /// <summary>The same phone on a new connection: it carries on as the same runner. Null when the key is wrong or it took too long.</summary>
    public LiveRunnerDto? Resume(string connectionId, string? resumeKey)
    {
        lock (_gate)
        {
            string? old = _runners.FirstOrDefault(r => r.Value.ResumeKey == resumeKey).Key;
            if (old is null || !_runners.Remove(old, out var runner))
            {
                return null;
            }
            runner.LostUtc = null;
            _runners[connectionId] = runner;
            return ToDto(runner);
        }
    }

    /// <summary>The connection dropped without a goodbye: the runner is kept for a while. Returns how it looks now, if there was one.</summary>
    public LiveRunnerDto? Lose(string connectionId, DateTime nowUtc)
    {
        lock (_gate)
        {
            if (!_runners.TryGetValue(connectionId, out var runner))
            {
                return null;
            }
            runner.LostUtc = nowUtc;
            return ToDto(runner);
        }
    }

    /// <summary>Forgets the runners who have been gone too long, and returns their ids.</summary>
    public IReadOnlyList<int> RemoveLost(DateTime nowUtc)
    {
        lock (_gate)
        {
            var gone = _runners.Where(r => (r.Value.IsVest ? r.Value.HeardUtc : r.Value.LostUtc) is { } since && nowUtc - since > WaitForReturn).Select(r => r.Key).ToList();
            return [.. gone.Select(key => Leave(key)).OfType<int>()];
        }
    }

    /// <summary>The runner's new state after a position, or null when the position is unusable or too soon after the last.</summary>
    public LiveRunnerDto? Move(string connectionId, double lat, double lon, double accuracyM, double timeMs)
    {
        lock (_gate)
        {
            return _runners.TryGetValue(connectionId, out var runner) ? Move(runner, new PhoneFixDto(lat, lon, accuracyM, timeMs), MinFixGapS) : null;
        }
    }

    /// <summary>A batch from a vest, oldest position first. The first one makes it a runner. Returns what the screens should be told.</summary>
    public IReadOnlyList<LiveRunnerDto> Receive(VestSender vest, IEnumerable<PhoneFixDto> fixes, DateTime nowUtc)
    {
        lock (_gate)
        {
            string key = VestKey(vest.Key);
            if (!_runners.TryGetValue(key, out var runner))
            {
                if (_runners.Count >= MaxRunners)
                {
                    return [];
                }
                _runners[key] = runner = new Runner(_nextId++, vest.Name, vest.IsTest, "", vest.Number) { Origin = vest.Origin };
            }
            runner.HeardUtc = nowUtc;
            return [.. fixes.Select(fix => Move(runner, fix, MinVestGapS)).OfType<LiveRunnerDto>()];
        }
    }

    /// <summary>Forgets one vest. Returns the runner's id, if it had one.</summary>
    public int? LeaveVest(string key) => Leave(VestKey(key));

    private static string VestKey(string key) => $"vest {key}";

    /// <summary>Forgets the club's trackers, or the simulated ones, and returns their ids.</summary>
    public IReadOnlyList<int> RemoveVests(bool simulated)
    {
        lock (_gate)
        {
            return [.. _runners.Where(r => r.Value.IsVest && r.Value.IsTest == simulated).Select(r => r.Key).ToList().Select(Leave).OfType<int>()];
        }
    }

    private LiveRunnerDto? Move(Runner runner, PhoneFixDto fix, double minGapS)
    {
        var (lat, lon, accuracyM, timeMs) = fix;
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || !double.IsFinite(accuracyM) || !double.IsFinite(timeMs) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180
            || accuracyM is < 0 or > AnalyticsDefaults.GpsMaxErrorM)
        {
            return null;
        }
        if (runner.FixCount >= MaxFixes)
        {
            return null;
        }
        if (runner.Origin is null)
        {
            _centre ??= (lat, lon);
            var (dx, dy) = GpsRun.ToMetres(_centre.Value.Lat, _centre.Value.Lon, lat, lon);
            runner.Origin = Math.Sqrt(dx * dx + dy * dy) <= SamePlaceM ? _centre : (lat, lon);
        }
        if (runner.FixCount == 0)
        {
            runner.StartMs = timeMs;
        }
        double timeS = (timeMs - runner.StartMs) / 1000;
        if (runner.FixCount > 0 && timeS - runner.LastFixS < minGapS)
        {
            return null;
        }
        var (x, y) = GpsRun.ToMetres(runner.Origin.Value.Lat, runner.Origin.Value.Lon, lat, lon);
        runner.Run.Add(new LocalFix(timeS, x, y, accuracyM));
        runner.FixCount++;
        runner.LastFixS = timeS;
        runner.LastAccuracyM = accuracyM;
        return ToDto(runner);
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
        var now = r.Run.Now();
        return new LiveRunnerDto(r.Id, r.Name, (r.Id - 1) % Colours, Math.Round(now.X, 2), Math.Round(now.Y, 2), r.LastAccuracyM,
            now.SpeedMs is { } v ? Math.Round(v * AnalyticsDefaults.KmhPerMs, 1) : null, Math.Round(now.DistanceM),
            now.FastestMs is { } f ? Math.Round(f * AnalyticsDefaults.KmhPerMs, 1) : null, Math.Round(now.DurationS, 2), r.IsTest, r.LostUtc is not null, r.Number);
    }
}
