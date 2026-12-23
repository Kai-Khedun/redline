using Microsoft.AspNetCore.SignalR;
using Redline.Api.Auth;
using Redline.Api.Contracts;

namespace Redline.Api.Live;

/// <summary>
/// Phones send their position, the big screen receives dots. A phone needs only the session's code; watching needs a
/// signed-in member of staff. A phone that disconnects is forgotten at once.
/// </summary>
public sealed class LiveHub(LiveSessions sessions) : Hub
{
    public const string Path = "/hubs/live";
    private const string SessionKey = "live-session";
    private const string WrongCodesKey = "wrong-codes";

    /// <summary>Wrong codes before a phone is disconnected, so nobody can find a session by trying codes.</summary>
    private const int MaxWrongCodes = 10;

    /// <summary>A phone joins. Sharing location is the person's own choice, made on the page before this is called.</summary>
    public async Task<LiveRunnerDto> Join(string code, string name, bool isTest)
    {
        var session = Find(code) ?? throw new HubException("That session has ended, or the code is wrong.");
        if (Context.Items.ContainsKey(SessionKey))
        {
            throw new HubException("This phone has already joined.");
        }
        var runner = session.Join(Context.ConnectionId, name, isTest) ?? throw new HubException("This session is full.");
        Context.Items[SessionKey] = session;
        await Groups.AddToGroupAsync(Context.ConnectionId, session.Phones);
        await Clients.Group(session.Watchers).SendAsync("runner", runner);
        return runner;
    }

    /// <summary>A phone's position. Returns the runner's own numbers, or null if the position couldn't be used.</summary>
    public async Task<LiveRunnerDto?> Move(double latitude, double longitude, double accuracyM, double timeMs)
    {
        // Joined, and the session is still open: it may have been ended, or have run its three hours.
        if (Joined() is not { } session || sessions.Find(session.Code, DateTime.UtcNow) is null)
        {
            throw new HubException("This session has ended.");
        }
        var runner = session.Move(Context.ConnectionId, latitude, longitude, accuracyM, timeMs);
        if (runner is not null)
        {
            await Clients.Group(session.Watchers).SendAsync("runner", runner);
        }
        return runner;
    }

    /// <summary>A big screen starts watching and gets everyone already taking part. Staff only.</summary>
    public async Task<IReadOnlyList<LiveRunnerDto>> Watch(string code)
    {
        var user = Context.User is null ? null : CurrentUser.FromPrincipal(Context.User);
        if (user is null || !user.CanReadSquad)
        {
            throw new HubException("Only staff can watch a live session.");
        }
        var session = Find(code) ?? throw new HubException("That session has ended.");
        await Groups.AddToGroupAsync(Context.ConnectionId, session.Watchers);
        return session.Everyone();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // Also after the session has ended: a phone's track is forgotten when it goes, whatever happened first.
        if (Joined() is { } session && session.Leave(Context.ConnectionId) is { } id)
        {
            await Clients.Group(session.Watchers).SendAsync("left", id);
        }
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>The session with this code. Too many wrong codes on one connection and it is closed.</summary>
    private LiveSession? Find(string code)
    {
        if (sessions.Find(code, DateTime.UtcNow) is { } session)
        {
            return session;
        }
        int wrong = Context.Items.TryGetValue(WrongCodesKey, out object? count) ? (int)count! + 1 : 1;
        Context.Items[WrongCodesKey] = wrong;
        if (wrong >= MaxWrongCodes)
        {
            Context.Abort();
        }
        return null;
    }

    private LiveSession? Joined() => Context.Items.TryGetValue(SessionKey, out object? session) ? session as LiveSession : null;
}

/// <summary>Ends sessions that have run their time, and tells their phones to stop and their screens to close.</summary>
public sealed class LiveSessionCleaner(LiveSessions sessions, IHubContext<LiveHub> hub) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var session in sessions.RemoveExpired(DateTime.UtcNow))
            {
                await hub.Clients.Groups(session.Phones, session.Watchers).SendAsync("ended", stoppingToken);
            }
        }
    }
}

/// <summary>Opening, checking and ending a live session.</summary>
public static class LiveEndpoints
{
    public static void MapLiveApi(this IEndpointRouteBuilder app)
    {
        app.MapHub<LiveHub>(LiveHub.Path); // no sign-in for phones: the hub checks the code, and staff for Watch

        // Public: the phone page checks its code before asking for the location.
        app.MapGet("/api/live/{code}", async (string code, LiveSessions sessions, Data.SquadDataCache cache, CancellationToken ct) =>
            sessions.Find(code, DateTime.UtcNow) is { } session
                ? Results.Ok(new LiveInviteDto(session.Code, (await cache.GetAsync(ct)).Club.Name))
                : Results.Problem("Ask for a new code: this session has ended, or the code is wrong.", statusCode: StatusCodes.Status404NotFound, title: "Session not found"))
            .WithTags("Live").Produces<LiveInviteDto>().ProducesProblem(StatusCodes.Status404NotFound);

        var staff = app.MapGroup("/api/live").WithTags("Live").AddEndpointFilter<CurrentUserFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
        staff.MapPost("/", (HttpContext http, LiveSessions sessions) =>
            !CurrentUserFilter.Current(http).IsStaff ? StaffOnly()
            : sessions.Open(DateTime.UtcNow) is { } session ? Results.Ok(new LiveSessionDto(session.Code, session.ExpiresUtc))
            : Results.Problem("End another live session first.", statusCode: StatusCodes.Status409Conflict, title: "Too many live sessions"))
            .Produces<LiveSessionDto>();
        staff.MapDelete("/{code}", async (string code, HttpContext http, LiveSessions sessions, IHubContext<LiveHub> hub, CancellationToken ct) =>
        {
            if (!CurrentUserFilter.Current(http).IsStaff)
            {
                return StaffOnly();
            }
            if (sessions.Find(code, DateTime.UtcNow) is { } session && sessions.Close(code))
            {
                await hub.Clients.Groups(session.Phones, session.Watchers).SendAsync("ended", ct);
            }
            return Results.NoContent();
        });
    }

    private static IResult StaffOnly() => Results.Problem("Live sessions are run by staff.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");
}
