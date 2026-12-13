using Microsoft.EntityFrameworkCore;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Infrastructure.Tracking;

namespace Redline.Seeder.Tracking;

/// <summary>
/// Registers each normalised tracking dataset (a folder under data/tracking) as a replay session plus a
/// <see cref="TrackingDataset"/> row. Runs on every seeder start and is idempotent (keyed by folder name), so a
/// database seeded before a dataset was added picks it up without a reset.
/// </summary>
internal static class TrackingRegistration
{
    /// <summary>Title of every replay session, as the brief asks the UI to label it (§7.8).</summary>
    public static string Title(TrackingManifest manifest) => $"Replay: open tracking data ({manifest.Source}), player names fictional";

    public static async Task<int> EnsureAsync(RedlineDbContext db, string? trackingRoot, TextWriter log, CancellationToken ct = default)
    {
        if (trackingRoot is null)
        {
            log.WriteLine("No data/tracking folder found: The Pulse will have no replays.");
            return 0;
        }
        var squad = await db.Squads.OrderBy(s => s.Id).FirstAsync(ct);
        var known = await db.TrackingDatasets.Select(t => t.FilePath).ToListAsync(ct);
        int added = 0;
        foreach (string folder in TrackingPaths.Datasets(trackingRoot))
        {
            string name = Path.GetFileName(folder);
            if (known.Contains(name))
            {
                continue;
            }
            var manifest = TrackingStore.ReadManifest(folder);
            double minutes = manifest.Periods.Sum(p => (p.EndFrame - p.StartFrame + 1) / manifest.FrameRateHz / 60);
            var session = new Session
            {
                SquadId = squad.Id,
                Date = manifest.MatchDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
                Type = SessionType.Match,
                MatchDayCode = null, // not part of the season's microcycle
                Title = Title(manifest),
                PlannedDurationMin = (int)Math.Round(minutes),
                Opponent = manifest.AwayTeamName,
            };
            db.Add(new TrackingDataset
            {
                Session = session,
                Source = manifest.Source,
                FilePath = name,
                FrameRateHz = manifest.FrameRateHz,
                PitchLengthM = manifest.PitchLengthM,
                PitchWidthM = manifest.PitchWidthM,
            });
            added++;
            log.WriteLine($"Registered tracking dataset '{name}' ({manifest.Source}, {manifest.Players.Count} players).");
        }
        await db.SaveChangesAsync(ct);
        return added;
    }
}
