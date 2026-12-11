using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Redline.Infrastructure;
using Scalar.AspNetCore;

// Phase 1: a minimal host so docker compose has a running API with a database health check.
// Endpoints, role policies (X-Demo-Role) and SignalR arrive in Phase 3/4 (brief §12).

var builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString(DependencyInjection.ConnectionStringName)
    ?? throw new InvalidOperationException($"Missing connection string 'ConnectionStrings:{DependencyInjection.ConnectionStringName}'.");

builder.Services.AddRedlineInfrastructure(connectionString);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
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

app.Run();

/// <summary>Exposed for WebApplicationFactory integration tests (Phase 3).</summary>
public partial class Program;
