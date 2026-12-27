using Microsoft.AspNetCore.SignalR;
using Redline.Api.Auth;
using Redline.Api.Contracts;

namespace Redline.Api.Live;

/// <summary>
/// Phones send their position, the big screen receives dots. A phone needs only the session's code; watching needs a
/// signed-in member of staff. A phone that leaves is forgotten at once; one whose connection drops may come back.
/// </summary>
public sealed class LiveHub(LiveSessions sessions) : Hub
{
    public const string Path = "/hubs/live";
    private const string SessionKey = "live-session";
    private const string WrongCodesKey = "wrong-codes";

    /// <summary>Wrong codes before a phone is disconnected, so nobody can find a session by trying codes.</summary>
    private const int MaxWrongCodes = 10;

    /// <summary>Positions a phone may send at once after a break: a little more than one a second for as long as it is waited for.</summary>
    private const int MaxFixesAtOnce = 150;

    /// <summary>
    /// A phone joins. Sharing location is the person's own choice, made on the page before this is called; under 18, a parent
    /// or guardian makes it. Who said yes has to come along, and isn't kept.
    /// </summary>
    /// <param name="agreedBy">"Adult" for themselves, or "Guardian" for somebody under 18.</param>
    public async Task<LiveJoinedDto> Join(string code, string name, bool isTest, string agreedBy)
    {
        if (agreedBy is not ("Adult" or "Guardian"))
        {
            throw new HubException("Say how old you are first. Under 18, a parent or guardian has to agree.");
        }
        var session = Find(code) ?? throw new HubException("That session has ended, or the code is wrong.");
        if (Context.Items.ContainsKey(SessionKey))
        {
            throw new HubException("This phone has already joined.");
        }
        var joined = session.Join(Context.ConnectionId, name, isTest) ?? throw new HubException("This session is full.");
        await TakePart(session, joined.Runner);
        return joined;
    }

    /// <summary>A phone whose connection dropped is back, on a new connection. Null when it was away too long: it can join again.</summary>
    public async Task<LiveRunnerDto?> Resume(string code, string resumeKey)
    {
        var session = Find(code) ?? throw new HubException("This session has ended.");
        if (Context.Items.ContainsKey(SessionKey) || session.Resume(Context.ConnectionId, resumeKey) is not { } runner)
        {
            return null;
        }
        await TakePart(session, runner);
        return runner;
    }

    /// <summary>The positions a phone saved up while it had no connection, oldest first. Returns the runner's own numbers after them.</summary>
    public async Task<LiveRunnerDto?> CatchUp(IReadOnlyList<PhoneFixDto> fixes)
    {
        LiveRunnerDto? runner = null;
        foreach (var fix in fixes.TakeLast(MaxFixesAtOnce))
        {
            runner = await Move(fix.Latitude, fix.Longitude, fix.AccuracyM, fix.TimeMs) ?? runner;
        }
        return runner;
    }

    /// <summary>Someone pressed Stop or closed the page: their dot and track are forgotten at once.</summary>
    public async Task Leave()
    {
        if (Joined() is { } session && session.Leave(Context.ConnectionId) is { } id)
        {
            await Clients.Group(session.Watchers).SendAsync("left", id);
        }
    }

    private async Task TakePart(LiveSession session, LiveRunnerDto runner)
    {
        Context.Items[SessionKey] = session;
        await Groups.AddToGroupAsync(Context.ConnectionId, session.Phones);
        await Clients.Group(session.Watchers).SendAsync("runner", runner);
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
        if (Joined() is { } session)
        {
            // Whoever stopped said so (Leave), so anyone still here has lost their signal and may come back. Once the session
            // has ended there is nothing to come back to.
            bool mayComeBack = sessions.Find(session.Code, DateTime.UtcNow) is not null;
            if (mayComeBack && session.Lose(Context.ConnectionId, DateTime.UtcNow) is { } runner)
            {
                await Clients.Group(session.Watchers).SendAsync("runner", runner);
            }
            else
            {
                await Leave();
            }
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

/// <summary>Ends sessions that have run their time, forgets phones that never came back, and tells the phones and screens.</summary>
public sealed class LiveSessionCleaner(LiveSessions sessions, IHubContext<LiveHub> hub) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var session in sessions.RemoveExpired(DateTime.UtcNow))
            {
                await hub.Clients.Groups(session.Phones, session.Watchers).SendAsync("ended", stoppingToken);
            }
            foreach (var (session, runnerId) in sessions.RemoveLost(DateTime.UtcNow))
            {
                await hub.Clients.Group(session.Watchers).SendAsync("left", runnerId, stoppingToken);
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
        staff.MapPost("/{code}/trackers", (string code, LiveSwitchDto request, HttpContext http, LiveSessions sessions, IHubContext<LiveHub> hub, CancellationToken ct) =>
            Switch(code, http, sessions, hub, simulated: false, session => session.TakesTrackers = request.On, ct)).Produces(StatusCodes.Status204NoContent);
        staff.MapPost("/{code}/simulation", (string code, LiveSwitchDto request, HttpContext http, LiveSessions sessions, IHubContext<LiveHub> hub, CancellationToken ct) =>
            Switch(code, http, sessions, hub, simulated: true, session => session.Simulation = request.On ? new SimulatedSquad() : null, ct)).Produces(StatusCodes.Status204NoContent);
    }

    /// <summary>Lets the club's trackers or the simulated vests in, or takes them out: off means their dots go at once.</summary>
    private static async Task<IResult> Switch(string code, HttpContext http, LiveSessions sessions, IHubContext<LiveHub> hub, bool simulated, Action<LiveSession> change, CancellationToken ct)
    {
        if (!CurrentUserFilter.Current(http).IsStaff)
        {
            return StaffOnly();
        }
        if (sessions.Find(code, DateTime.UtcNow) is not { } session)
        {
            return Results.Problem("This session has ended.", statusCode: StatusCodes.Status404NotFound, title: "Session not found");
        }
        change(session);
        foreach (int id in session.RemoveVests(simulated)) // switched on again starts afresh
        {
            await hub.Clients.Group(session.Watchers).SendAsync("left", id, ct);
        }
        return Results.NoContent();
    }

    private static IResult StaffOnly() => Results.Problem("Live sessions are run by staff.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");
}
