using System.Diagnostics;
using System.Threading.RateLimiting;
using Redline.Api.Live;

namespace Redline.Api.Auth;

/// <summary>
/// Limits and timings for a club's own copy (the public demo has stricter limits of its own, see <see cref="PublicDemo"/>).
/// The limits are far above what a person needs: they are there so that one broken script, or someone guessing
/// passwords, can't slow Redline down for everybody else.
/// </summary>
public static class RequestLimits
{
    /// <summary>A page needs about ten requests.</summary>
    private const int RequestsPerMinute = 1200;

    /// <summary>From one address: fifty trackers on the club's Wi-Fi, each sending once a second, twice over.</summary>
    private const int TrackerBatchesPerMinute = 6000;

    /// <summary>For everyone at one address together, because a whole squad may sign in on the club's Wi-Fi before training. Each account also locks itself after a few wrong passwords.</summary>
    private const int SignInsPerMinute = 120;

    /// <summary>Reading a large GPS file takes a lot of memory, so the server reads this many at a time.</summary>
    private const int UploadsAtOnce = 2;
    private const int UploadsWaiting = 20;

    /// <summary>Slower than this and it is written to the log: people start to notice waiting at about a second.</summary>
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(800);

    public static void AddRequestLimits(this IServiceCollection services) => services.AddRateLimiter(o =>
    {
        o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create<HttpContext, string>(http => IsPost(http, TrackersEndpoints.IntakePath)
                ? RateLimitPartition.GetFixedWindowLimiter($"trackers {Address(http)}", _ => PerMinute(TrackerBatchesPerMinute))
                : RateLimitPartition.GetFixedWindowLimiter(Person(http), _ => PerMinute(RequestsPerMinute))),
            PartitionedRateLimiter.Create<HttpContext, string>(http => IsPost(http, "/api/auth")
                ? RateLimitPartition.GetFixedWindowLimiter(Address(http), _ => PerMinute(SignInsPerMinute))
                : RateLimitPartition.GetNoLimiter("no limit")),
            PartitionedRateLimiter.Create<HttpContext, string>(http => IsPost(http, "/api/runs/preview") || IsPost(http, "/api/me/runs") || IsPost(http, "/api/vests/files")
                ? RateLimitPartition.GetConcurrencyLimiter("everyone", _ => new ConcurrencyLimiterOptions { PermitLimit = UploadsAtOnce, QueueLimit = UploadsWaiting })
                : RateLimitPartition.GetNoLimiter("no limit")));
        o.OnRejected = async (context, ct) => await Results.Problem("That's a lot at once. Wait a minute and try again.",
            statusCode: StatusCodes.Status429TooManyRequests, title: "Slow down a little").ExecuteAsync(context.HttpContext);
    });

    /// <summary>
    /// Says in every answer how long the server took ("Server-Timing", shown by the browser's developer tools), and logs the
    /// slow ones. Only the kind of request is logged, never the address itself: an invite link in it is a key.
    /// </summary>
    public static void UseTimings(this WebApplication app) => app.Use(async (context, next) =>
    {
        long start = Stopwatch.GetTimestamp();
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["Server-Timing"] = FormattableString.Invariant($"app;dur={Stopwatch.GetElapsedTime(start).TotalMilliseconds:0.0}");
            return Task.CompletedTask;
        });
        await next();
        var took = Stopwatch.GetElapsedTime(start);
        if (took > Slow && !context.Request.Path.StartsWithSegments("/hubs")) // a hub's connection stays open on purpose
        {
            string kind = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unknown";
            app.Logger.LogWarning("Slow answer: {Method} {Kind} took {Milliseconds:0} ms.", context.Request.Method, kind, took.TotalMilliseconds);
        }
    });

    private static FixedWindowRateLimiterOptions PerMinute(int permits) => new() { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) };

    /// <summary>The signed-in account, or the address of someone who isn't signed in.</summary>
    private static string Person(HttpContext http) => http.User.FindFirst(AppClaims.Subject)?.Value is { } subject ? $"account {subject}" : Address(http);

    private static string Address(HttpContext http) => $"address {http.Connection.RemoteIpAddress}";

    private static bool IsPost(HttpContext http, string path) => HttpMethods.IsPost(http.Request.Method) && http.Request.Path.StartsWithSegments(path);
}
