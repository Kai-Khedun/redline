using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Data;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Pulse;

/// <summary>
/// Loads replays on first use and keeps them in memory (a 97-minute match is ~40 MB prepared). Datasets are registered
/// in the database by the seeder; their frames are read from the tracking folder (config <c>Tracking:Directory</c>, or
/// data/tracking found above the app).
/// </summary>
public sealed class ReplayLibrary(IServiceScopeFactory scopes, SquadDataCache squad, IConfiguration configuration, ILogger<ReplayLibrary> log)
{
    private readonly ConcurrentDictionary<int, ReplayDataset> _loaded = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The tracking folder, or null if there is none.</summary>
    public string? Root => TrackingPaths.Resolve(configuration[TrackingPaths.ConfigKey], AppContext.BaseDirectory);

    /// <summary>Every registered replay with its session.</summary>
    public async Task<IReadOnlyList<TrackingDataset>> ListAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RedlineDbContext>();
        return await db.TrackingDatasets.AsNoTracking().Include(t => t.Session).OrderBy(t => t.SessionId).ToListAsync(ct);
    }

    /// <summary>The replay for a session, or null when there is none (or its files are missing).</summary>
    public async Task<ReplayDataset?> GetAsync(int sessionId, CancellationToken ct)
    {
        if (_loaded.TryGetValue(sessionId, out var ready))
        {
            return ready;
        }
        await _gate.WaitAsync(ct);
        try
        {
            if (_loaded.TryGetValue(sessionId, out ready))
            {
                return ready;
            }
            var dataset = await LoadAsync(sessionId, ct);
            if (dataset is not null)
            {
                _loaded[sessionId] = dataset;
            }
            return dataset;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ReplayDataset?> LoadAsync(int sessionId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RedlineDbContext>();
        var row = await db.TrackingDatasets.AsNoTracking().Include(t => t.Session).FirstOrDefaultAsync(t => t.SessionId == sessionId, ct);
        string? root = Root;
        if (row is null || root is null)
        {
            return null;
        }
        // The folder name comes from the database: make sure it can't point outside the tracking folder.
        string folder = Path.GetFullPath(Path.Combine(root, row.FilePath));
        if (!folder.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !Directory.Exists(folder))
        {
            log.LogWarning("Tracking dataset folder {Folder} for session {SessionId} is missing or outside {Root}.", row.FilePath, sessionId, root);
            return null;
        }
        var config = (await squad.GetAsync(ct)).Config;
        var started = System.Diagnostics.Stopwatch.StartNew();
        var dataset = await Task.Run(() => ReplayDataset.Build(sessionId, row.Session.Title, TrackingStore.Read(folder), config), ct);
        log.LogInformation("Loaded replay {Folder} ({Frames} frames, {Players} players) in {Seconds:0.0} s.",
            row.FilePath, dataset.FrameCount, dataset.Players.Count(p => p is not null), started.Elapsed.TotalSeconds);
        return dataset;
    }
}

/// <summary>Prepares every replay in the background when the API starts, so the first viewer doesn't wait for it.</summary>
public sealed class ReplayWarmup(ReplayLibrary library, ILogger<ReplayWarmup> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            foreach (var row in await library.ListAsync(stoppingToken))
            {
                await library.GetAsync(row.SessionId, stoppingToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Replay warm-up failed; replays will load on first use.");
        }
    }
}
