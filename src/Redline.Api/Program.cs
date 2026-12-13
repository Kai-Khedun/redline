using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Redline.Api.Data;
using Redline.Api.Demo;
using Redline.Api.Endpoints;
using Redline.Api.Onboarding;
using Redline.Api.Rtp;
using Redline.Api.Setup;
using Redline.Api.Trust;
using Redline.Api.Planner;
using Redline.Api.Pulse;
using Redline.Infrastructure;
using Scalar.AspNetCore;

// Redline API. Roles come from the X-Demo-Role header and are enforced on the server (brief §2);
// real authentication arrives in Phase 6.

var builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString(DependencyInjection.ConnectionStringName)
    ?? throw new InvalidOperationException($"Missing connection string 'ConnectionStrings:{DependencyInjection.ConnectionStringName}'.");

builder.Services.AddRedlineInfrastructure(connectionString);
builder.Services.AddSingleton<SquadDataCache>();
builder.Services.AddSingleton<ReplayLibrary>();
builder.Services.AddSingleton<PulseSessions>();
builder.Services.AddHostedService<PulseTicker>();
builder.Services.AddHostedService<ReplayWarmup>();
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((doc, _, _) =>
{
    doc.Info.Title = "Redline API";
    doc.Info.Description = $"Demo roles: send the {DemoUser.RoleHeader} header (HeadOfPerformance, Coach, Physio, Athlete + {DemoUser.AthleteHeader}).";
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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => true });
app.MapGet("/", () => Results.Ok(new { name = "Redline API", docs = "/scalar" })).ExcludeFromDescription();
app.MapRedlineApi();
app.MapPulseApi();
app.MapPlannerApi();
app.MapOnboardingApi();
app.MapMeApi();
app.MapRtpApi();
app.MapSetupApi();
app.MapDataTrustApi();

app.Run();

/// <summary>Exposed for WebApplicationFactory integration tests.</summary>
public partial class Program;
