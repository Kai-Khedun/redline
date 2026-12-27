using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Live;

/// <summary>When each tracker last sent something, in memory only: enough to see that a new one works.</summary>
public sealed class LastHeard
{
    private readonly ConcurrentDictionary<int, DateTime> _utc = new();
    public DateTime? this[int trackerId] => _utc.TryGetValue(trackerId, out var at) ? at : null;
    public void Now(int trackerId) => _utc[trackerId] = DateTime.UtcNow;
    public void Forget(int trackerId) => _utc.TryRemove(trackerId, out _);
}

/// <summary>
/// Live trackers: one address (POST /api/track) any device can send to, each with a key of its own. A key belongs to one
/// player and can only send that player's positions, never read anything. They are shown while staff have a live session open
/// that lets trackers in, and thrown away otherwise; nothing is stored either way.
/// </summary>
public static class TrackersEndpoints
{
    public const string IntakePath = "/api/track";
    private const string KeyHeader = "X-Tracker-Key";
    private const string KeyStart = "rlt_";
    private const int KeyBytes = 32;
    private const int MaxTrackers = 60;
    private const int MaxNameLength = 32;
    /// <summary>A minute at ten a second, for a tracker that had no signal for a while.</summary>
    private const int MaxFixesPerBatch = 600;
    private const long MaxBatchBytes = 100_000;

    public static void MapTrackersApi(this IEndpointRouteBuilder app)
    {
        app.MapPost(IntakePath, Receive).WithTags("Live trackers").WithMetadata(new RequestSizeLimitAttribute(MaxBatchBytes))
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status400BadRequest);
        var trackers = app.MapGroup("/api/trackers").WithTags("Live trackers").AddEndpointFilter<CurrentUserFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
        trackers.MapGet("/", List);
        trackers.MapPost("/", Create);
        trackers.MapDelete("/{id:int}", Remove);
    }

    /// <summary>One batch from one tracker.</summary>
    private static async Task<Results<Ok<TrackerAnswerDto>, ProblemHttpResult>> Receive(TrackerBatchDto batch, HttpContext http, SquadDataCache cache, LiveSessions sessions,
        LastHeard heard, IHubContext<LiveHub> hub, CancellationToken ct)
    {
        string key = http.Request.Headers[KeyHeader].ToString();
        var data = await cache.GetAsync(ct);
        string hash = Hash(key);
        if (key.Length == 0 || data.Devices.FirstOrDefault(d => d.Type == DeviceType.LiveTracker && d.KeyHash == hash) is not { } tracker)
        {
            return Problem(StatusCodes.Status401Unauthorized, "Unknown key", $"Send the tracker's key in the {KeyHeader} header.");
        }
        if (batch.Fixes is null or { Count: 0 or > MaxFixesPerBatch })
        {
            return Problem(StatusCodes.Status400BadRequest, "Nothing usable", $"Send 1 to {MaxFixesPerBatch} positions at a time.");
        }
        heard.Now(tracker.Id);
        var open = sessions.TakingTrackers(DateTime.UtcNow);
        string sender = $"tracker {tracker.Id}";
        if (tracker.AthleteId is not { } id || data.Find(id) is not { } athlete || !data.HasConsent(athlete, ConsentType.GpsPerformance))
        {
            foreach (var session in open)
            {
                if (session.LeaveVest(sender) is { } dot) // consent was taken back while they were on screen
                {
                    await hub.Clients.Group(session.Watchers).SendAsync("left", dot, ct);
                }
            }
            return TypedResults.Ok(new TrackerAnswerDto(false, "The player this tracker belongs to hasn't agreed to GPS data."));
        }
        var vest = new VestSender(sender, athlete.FullName, athlete.ShirtNumber, IsTest: false);
        foreach (var session in open)
        {
            await ShowAsync(session, vest, batch.Fixes.Select(f => new PhoneFixDto(f.Lat, f.Lon, f.Acc, f.T)), hub, ct);
        }
        return TypedResults.Ok(open.Count > 0 ? new TrackerAnswerDto(true, null) : new TrackerAnswerDto(false, "No live session is letting trackers in."));
    }

    /// <summary>Puts a vest's batch on every screen watching a session. Real and simulated vests take the same road.</summary>
    public static async Task ShowAsync(LiveSession session, VestSender vest, IEnumerable<PhoneFixDto> fixes, IHubContext<LiveHub> hub, CancellationToken ct)
    {
        foreach (var runner in session.Receive(vest, fixes, DateTime.UtcNow))
        {
            await hub.Clients.Group(session.Watchers).SendAsync("runner", runner, ct);
        }
    }

    private static async Task<Results<Ok<List<TrackerDto>>, ProblemHttpResult>> List(HttpContext http, SquadDataCache cache, LastHeard heard, CancellationToken ct)
    {
        if (!MayManage(http, out _, out var refusal))
        {
            return refusal;
        }
        var data = await cache.GetAsync(ct);
        return TypedResults.Ok(data.Devices.Where(d => d.Type == DeviceType.LiveTracker).OrderBy(d => d.Serial).Select(d => ToDto(d, data, heard)).ToList());
    }

    private static async Task<Results<Ok<TrackerKeyDto>, ProblemHttpResult>> Create(NewTrackerDto request, HttpContext http, RedlineDbContext db, SquadDataCache cache, LastHeard heard, CancellationToken ct)
    {
        if (!MayManage(http, out var user, out var refusal))
        {
            return refusal;
        }
        var data = await cache.GetAsync(ct);
        string name = (request.Name ?? "").Trim();
        if (name.Length is 0 or > MaxNameLength)
        {
            return Problem(StatusCodes.Status400BadRequest, "Name the tracker", $"Give it a name of up to {MaxNameLength} characters, the same as on its sticker.");
        }
        if (data.Find(request.AthleteId) is not { } athlete || !data.HasConsent(athlete, ConsentType.GpsPerformance))
        {
            return Problem(StatusCodes.Status409Conflict, "Consent needed", "Choose a player who has agreed to GPS data. Under 18, a parent or guardian has to agree too.");
        }
        if (await db.Devices.AnyAsync(d => d.Serial == name, ct))
        {
            return Problem(StatusCodes.Status409Conflict, "Name taken", $"There is already a vest or tracker called {name}.");
        }
        if (await db.Devices.CountAsync(d => d.Type == DeviceType.LiveTracker, ct) >= MaxTrackers)
        {
            return Problem(StatusCodes.Status409Conflict, "Too many trackers", $"Remove one first: there can be {MaxTrackers}.");
        }
        string key = KeyStart + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(KeyBytes));
        var tracker = new Device { Serial = name, Type = DeviceType.LiveTracker, AthleteId = athlete.Id, PairedUtc = DateTime.UtcNow, KeyHash = Hash(key) };
        db.Devices.Add(tracker);
        db.AuditLogs.Add(Audit(user, "Write", athlete.Id));
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(new TrackerKeyDto(ToDto(tracker, data, heard), key, IntakePath));
    }

    /// <summary>Takes a tracker's key away: from now on it is a stranger.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> Remove(int id, HttpContext http, RedlineDbContext db, SquadDataCache cache, LastHeard heard, CancellationToken ct)
    {
        if (!MayManage(http, out var user, out var refusal))
        {
            return refusal;
        }
        if (await db.Devices.FirstOrDefaultAsync(d => d.Id == id && d.Type == DeviceType.LiveTracker, ct) is { } tracker)
        {
            db.Devices.Remove(tracker);
            db.AuditLogs.Add(Audit(user, "Delete", tracker.AthleteId));
            await db.SaveChangesAsync(ct);
            cache.Invalidate();
            heard.Forget(id);
        }
        return TypedResults.NoContent();
    }

    private static TrackerDto ToDto(Device tracker, SquadData data, LastHeard heard)
    {
        var athlete = tracker.AthleteId is { } id ? data.Find(id) : null;
        return new TrackerDto(tracker.Id, tracker.Serial, athlete?.Id, athlete?.FullName, athlete is not null && data.HasConsent(athlete, ConsentType.GpsPerformance), heard[tracker.Id]);
    }

    /// <summary>A key is 32 random bytes, so nobody can guess one: a plain SHA-256 is enough, unlike for a password.</summary>
    private static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    private static AuditLog Audit(CurrentUser user, string action, int? athleteId) =>
        new() { Actor = user.Actor, Role = user.Role.ToString(), Action = action, Entity = "LiveTracker", EntityId = athleteId?.ToString(), TimestampUtc = DateTime.UtcNow };

    private static bool MayManage(HttpContext http, out CurrentUser user, out ProblemHttpResult refusal)
    {
        user = CurrentUserFilter.Current(http);
        refusal = Problem(StatusCodes.Status403Forbidden, "Not available for your role", "Only the Head of Performance manages trackers.");
        return user.Role == UserRole.HeadOfPerformance;
    }

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
