using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;

namespace Redline.Api.Auth;

/// <summary>
/// Public demo mode (Demo:Public): Redline on the open internet, where every visitor shares the same fictional players.
/// It keeps two promises. Nothing a visitor enters is saved: an uploaded run is worked out and forgotten, and a live
/// session is only in memory until it ends (three hours at most), where anyone with its code can watch. And no single visitor
/// can use up the server.
/// </summary>
public static class PublicDemo
{
    /// <summary>What a visitor reads when they try to save something.</summary>
    public const string NothingSaved = "This is the public demo, so saving is switched off.";

    // Limits per visitor (one internet address). A page needs about ten requests, so these only stop abuse. They are
    // generous because a whole classroom or club can share one address.
    private const int RequestsPerMinute = 600;
    private const int UploadsPerMinute = 12;
    private const int LiveSessionsPerTenMinutes = 5;
    private const int OpenConnections = 30;

    /// <summary>Reading a large GPS file takes a lot of memory, so the server reads this many at a time.</summary>
    private const int UploadsAtOnce = 2;
    private const int UploadsWaiting = 10;

    private const string UploadPath = "/api/runs/preview";
    private const string LivePath = "/api/live";

    /// <summary>
    /// The only requests that aren't plain reads and still work. None of them writes to the database: a demo sign-in
    /// makes a token, the planner and an uploaded run are worked out and forgotten, and live sessions stay in memory.
    /// Anything new is refused until it is added here.
    /// </summary>
    private static bool SavesNothing(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method)
        || (HttpMethods.IsPost(request.Method) && request.Path.Value?.TrimEnd('/') is "/api/auth/demo" or "/api/planner/project" or UploadPath or LivePath)
        || (HttpMethods.IsPost(request.Method) && request.Path.StartsWithSegments(LivePath) && request.Path.Value!.EndsWith("/simulation", StringComparison.Ordinal))
        || (HttpMethods.IsDelete(request.Method) && request.Path.StartsWithSegments(LivePath))
        || request.Path.StartsWithSegments("/hubs");

    public static void AddPublicDemo(this IServiceCollection services)
    {
        // The web server in front passes on each visitor's address. The API can't be reached any other way in this mode
        // (docker-compose.public.yml publishes no port for it), so the header can be trusted.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });
        services.AddRateLimiter(o =>
        {
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PerVisitor("requests", _ => true, RequestsPerMinute, TimeSpan.FromMinutes(1)),
                PerVisitor("uploads", IsUpload, UploadsPerMinute, TimeSpan.FromMinutes(1)),
                PerVisitor("live", IsNewLiveSession, LiveSessionsPerTenMinutes, TimeSpan.FromMinutes(10)),
                AtOnce(IsConnection, Visitor, OpenConnections, waiting: 0),
                AtOnce(IsUpload, _ => "everyone", UploadsAtOnce, UploadsWaiting));
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (context, ct) => await Results.Problem("That's a lot at once. Wait a minute and try again.",
                statusCode: StatusCodes.Status429TooManyRequests, title: "Slow down a little").ExecuteAsync(context.HttpContext);
        });
    }

    public static void UsePublicDemo(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseRateLimiter();
        app.Use(async (context, next) =>
        {
            if (SavesNothing(context.Request))
            {
                await next();
                return;
            }
            await Results.Problem(NothingSaved, statusCode: StatusCodes.Status403Forbidden, title: "Public demo").ExecuteAsync(context);
        });
    }

    private static bool IsUpload(HttpRequest request) => HttpMethods.IsPost(request.Method) && request.Path.StartsWithSegments(UploadPath);

    private static bool IsNewLiveSession(HttpRequest request) => HttpMethods.IsPost(request.Method) && request.Path.StartsWithSegments(LivePath);

    /// <summary>An open connection to a hub (match replay or live session). It counts for as long as it lasts.</summary>
    private static bool IsConnection(HttpRequest request) => HttpMethods.IsGet(request.Method) && request.Path.StartsWithSegments("/hubs");

    /// <summary>One visitor. An IPv6 home gets a whole /64 block of addresses, so the block counts as one visitor.</summary>
    private static string Visitor(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress ?? IPAddress.None;
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();
    }

    private static PartitionedRateLimiter<HttpContext> PerVisitor(string name, Func<HttpRequest, bool> applies, int permits, TimeSpan window) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context => applies(context.Request)
            ? RateLimitPartition.GetFixedWindowLimiter($"{name} {Visitor(context)}", _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window })
            : RateLimitPartition.GetNoLimiter("no limit"));

    private static PartitionedRateLimiter<HttpContext> AtOnce(Func<HttpRequest, bool> applies, Func<HttpContext, string> who, int permits, int waiting) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context => applies(context.Request)
            ? RateLimitPartition.GetConcurrencyLimiter(who(context), _ => new ConcurrencyLimiterOptions { PermitLimit = permits, QueueLimit = waiting })
            : RateLimitPartition.GetNoLimiter("no limit"));
}
