using System.Security.Cryptography;

namespace Redline.Api.Vests;

/// <summary>A recording that has been read but not saved yet.</summary>
/// <param name="Owner">Who uploaded it: only they can save it.</param>
/// <param name="Simulated">From pretend vests: the session it makes says so.</param>
public sealed record PendingVest(string Id, string Owner, string? Vest, VestTotals Totals, bool Simulated, DateTime ReadUtc);

/// <summary>
/// Recordings between reading and saving. They stay in memory for half an hour, so the totals that are saved are always the
/// ones the server worked out itself, never numbers sent back by a browser.
/// </summary>
public sealed class PendingVests(TimeProvider clock)
{
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(30);
    private const int MaxWaiting = 500;
    private const int IdBytes = 12;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, PendingVest> _waiting = [];

    /// <summary>Keeps a recording and returns its id, or null when there are too many waiting.</summary>
    public string? Add(string owner, string? vest, VestTotals totals, bool simulated)
    {
        lock (_gate)
        {
            Forget();
            if (_waiting.Count >= MaxWaiting)
            {
                return null;
            }
            var recording = new PendingVest(RandomNumberGenerator.GetHexString(IdBytes * 2, lowercase: true), owner, vest, totals, simulated, clock.GetUtcNow().UtcDateTime);
            _waiting[recording.Id] = recording;
            return recording.Id;
        }
    }

    public PendingVest? Find(string owner, string id)
    {
        lock (_gate)
        {
            Forget();
            return _waiting.GetValueOrDefault(id) is { } recording && recording.Owner == owner ? recording : null;
        }
    }

    public void Remove(IEnumerable<string> ids)
    {
        lock (_gate)
        {
            foreach (string id in ids)
            {
                _waiting.Remove(id);
            }
        }
    }

    private void Forget()
    {
        var before = clock.GetUtcNow().UtcDateTime - Kept;
        foreach (var old in _waiting.Values.Where(r => r.ReadUtc < before).ToList())
        {
            _waiting.Remove(old.Id);
        }
    }
}
