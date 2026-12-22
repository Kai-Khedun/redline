using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Redline.Api.Contracts;
using Redline.Infrastructure;
using Redline.Seeder;
using Redline.Seeder.Generation;
using Redline.Seeder.Tracking;
using Redline.Infrastructure.Tracking;
using Testcontainers.PostgreSql;

namespace Redline.Api.Tests;

/// <summary>
/// One seeded PostgreSQL (Testcontainers) and one in-process API for the whole test class.
/// The database is the real default demo dataset (seed 2026, 20 weeks), so the tests check the actual storylines.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
    private WebApplicationFactory<ApiMarker>? _factory;

    public IReadOnlyDictionary<string, int> AthleteIds { get; private set; } = new Dictionary<string, int>();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using (var db = DependencyInjection.CreateContext(_postgres.GetConnectionString()))
        {
            await DatabaseSeeder.SeedAsync(db, SeasonGenerator.Generate(GeneratorSettings.Default), reset: false, TextWriter.Null);
            // The repository's committed replay (data/tracking), registered the way the seeder does it.
            await TrackingRegistration.EnsureAsync(db, TrackingPaths.Resolve(null, AppContext.BaseDirectory), TextWriter.Null);
        }

        _factory = new WebApplicationFactory<ApiMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Redline", _postgres.GetConnectionString());
        });

        var options = await Anonymous().GetFromJsonAsync<AuthOptionsDto>("/api/auth/options");
        AthleteIds = options!.Athletes.ToDictionary(a => a.Name, a => a.Id);
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
        await _postgres.DisposeAsync();
    }

    /// <summary>
    /// A client signed in as a role through the demo sign-in (the test host runs in Development, where Demo:Enabled is
    /// on), sending the token as "Authorization: Bearer". Null role = a client that is not signed in.
    /// </summary>
    public HttpClient Client(string? role, int? athleteId = null)
    {
        var client = _factory!.CreateClient();
        if (role is not null)
        {
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token(role, athleteId));
        }
        return client;
    }

    /// <summary>A demo sign-in token for a role (and athlete). Fails the test if the sign-in is refused.</summary>
    public string Token(string role, int? athleteId = null)
    {
        using var anonymous = _factory!.CreateClient();
        var response = anonymous.PostAsJsonAsync("/api/auth/demo", new { role, athleteId }).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        return response.Content.ReadFromJsonAsync<AuthSessionDto>().GetAwaiter().GetResult()!.AccessToken;
    }

    /// <summary>A client with no sign-in at all.</summary>
    public HttpClient Anonymous() => _factory!.CreateClient();

    public RedlineDbContext NewDb() => DependencyInjection.CreateContext(_postgres.GetConnectionString());

    /// <summary>After writing to the database directly, drop the API's in-memory copy.</summary>
    public void InvalidateCache() => _factory!.Services.GetRequiredService<Redline.Api.Data.SquadDataCache>().Invalidate();

    public int Id(string name) => AthleteIds[name];

    /// <summary>A service from the running API (e.g. the replay library).</summary>
    public T Service<T>() where T : notnull => _factory!.Services.GetRequiredService<T>();

    /// <summary>A SignalR connection to the Pulse hub over the in-memory test server (long polling). Null role = no token.</summary>
    public HubConnection PulseHub(string? role, int? athleteId = null) => Hub("/hubs/pulse", role, athleteId);

    public HubConnection Hub(string path, string? role, int? athleteId = null)
    {
        string? token = role is null ? null : Token(role, athleteId);
        return new HubConnectionBuilder()
            .WithUrl(new Uri(_factory!.Server.BaseAddress, path), o =>
            {
                o.Transports = HttpTransportType.LongPolling;
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult(token);
            })
            .Build();
    }

    /// <summary>The same API with other settings (e.g. demo sign-in off), sharing this class's database.</summary>
    public WebApplicationFactory<ApiMarker> WithSettings(params (string Key, string Value)[] settings) =>
        _factory!.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });
}
