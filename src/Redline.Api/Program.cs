using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Api.Endpoints;
using Redline.Api.Onboarding;
using Redline.Api.Rtp;
using Redline.Api.Setup;
using Redline.Api.Trust;
using Redline.Api.Vests;
using Redline.Api.Live;
using Redline.Api.Online;
using Redline.Api.Planner;
using Redline.Api.Pulse;
using Redline.Api.Reports;
using Redline.Api.Runs;
using Redline.Infrastructure;
using Redline.Infrastructure.Identity;
using Scalar.AspNetCore;

// Redline API. Callers sign in (ASP.NET Core Identity accounts, or a one-click demo role on a local demo stack) and send
// the signed JWT they get back; every permission is then decided on the server from the token's role (brief §2).

var builder = WebApplication.CreateBuilder(args);
if (args is [OnlineRecorder.Flag, _])
{
    OnlineRecorder.Configure(builder.Configuration);
}

string connectionString = builder.Configuration.GetConnectionString(DependencyInjection.ConnectionStringName)
    ?? throw new InvalidOperationException($"Missing connection string 'ConnectionStrings:{DependencyInjection.ConnectionStringName}'.");

builder.Services.AddRedlineInfrastructure(connectionString);

// ---- Sign-in: Identity accounts (password hashing, lockout) and JWT bearer tokens
var authSettings = builder.Configuration.GetSection(AuthSettings.Section).Get<AuthSettings>() ?? new AuthSettings();
var signingKey = TokenService.LoadKey(authSettings, builder.Environment.IsDevelopment());
builder.Services.AddSingleton(authSettings);
builder.Services.AddSingleton(new TokenService(signingKey, authSettings, TimeProvider.System));
builder.Services.Configure<DemoSettings>(builder.Configuration.GetSection(DemoSettings.Section));
bool publicDemo = builder.Configuration.GetSection(DemoSettings.Section).Get<DemoSettings>()?.Public ?? false;
if (publicDemo)
{
    builder.Services.AddPublicDemo();
}
else
{
    builder.Services.AddRequestLimits();
}
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = AuthSettings.MinPasswordLength;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 1;
        o.Lockout.MaxFailedAccessAttempts = AuthSettings.MaxFailedAttempts;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(AuthSettings.LockoutMinutes);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole<int>>()
    .AddEntityFrameworkStores<RedlineDbContext>()
    .AddSignInManager();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false; // keep "role", "sub", "athlete_id" as they are in the token
    o.TokenValidationParameters = TokenService.ValidationParameters(signingKey, authSettings);
    o.Events = new JwtBearerEvents
    {
        // Browsers can't send headers on a WebSocket, so the SignalR client puts the token in the query string.
        OnMessageReceived = context =>
        {
            string? token = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && (context.HttpContext.Request.Path.StartsWithSegments(PulseHub.Path) || context.HttpContext.Request.Path.StartsWithSegments(LiveHub.Path)))
            {
                context.Token = token;
            }
            return Task.CompletedTask;
        },
    };
});
builder.Services.AddAuthorization();
builder.Services.AddHostedService<DemoStaffAccounts>();

builder.Services.AddSingleton<SquadDataCache>();
builder.Services.AddSingleton<ReplayLibrary>();
builder.Services.AddSingleton<PulseSessions>();
builder.Services.AddSingleton<LiveSessions>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PendingVests>();
builder.Services.AddHostedService<LiveSessionCleaner>();
builder.Services.AddHostedService<SimulatedVests>();
builder.Services.AddSingleton<LastHeard>();
builder.Services.AddHostedService<PulseTicker>();
builder.Services.AddHostedService<WarmUp>();
builder.Services.AddSignalR()
    // Often enough for a phone to notice within ten seconds that its connection is gone (useLive.ts counts on it).
    .AddHubOptions<LiveHub>(o => o.KeepAliveInterval = TimeSpan.FromSeconds(4))
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((doc, _, _) =>
{
    doc.Info.Title = "Redline API";
    doc.Info.Description = "Sign in with POST /api/auth/login (or /api/auth/demo on a demo stack), then send \"Authorization: Bearer <accessToken>\".";
    return Task.CompletedTask;
}));
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict; // numbers are numbers (also in the generated TS types)
});
builder.Services.AddHealthChecks().AddDbContextCheck<RedlineDbContext>("database");

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseTimings();
if (publicDemo)
{
    app.UsePublicDemo(); // before anything else can run: refuses every request that would save something
}
app.UseAuthentication();
if (!publicDemo)
{
    app.UseRateLimiter(); // after the sign-in is known: the limits are per person
}
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => true });
app.MapGet("/", () => Results.Ok(new { name = "Redline API", docs = "/scalar" })).ExcludeFromDescription();
app.MapAuthApi();
app.MapRedlineApi();
app.MapPulseApi();
app.MapPlannerApi();
app.MapOnboardingApi();
app.MapMeApi();
app.MapRtpApi();
app.MapSetupApi();
app.MapDataTrustApi();
app.MapWeeklyReportApi();
app.MapRunsApi();
app.MapLiveApi();
app.MapVestsApi();
app.MapTrackersApi();

// "--record folder" writes down every answer for the online copy and stops (docs/ONLINE.md); otherwise this is the server.
if (args is [OnlineRecorder.Flag, string folder])
{
    await OnlineRecorder.RunAsync(app, folder);
    return;
}
app.Run();

/// <summary>Exposed for WebApplicationFactory integration tests.</summary>
public partial class Program;
