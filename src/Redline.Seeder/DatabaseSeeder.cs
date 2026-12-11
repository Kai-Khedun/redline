using Microsoft.EntityFrameworkCore;
using Redline.Infrastructure;
using Redline.Seeder.Generation;

namespace Redline.Seeder;

internal enum SeedOutcome
{
    Seeded,
    /// <summary>The database already holds this exact dataset: nothing to do.</summary>
    AlreadySeeded,
    /// <summary>The database holds different data; re-run with --reset to replace it.</summary>
    Conflict,
}

/// <summary>Applies migrations and writes the generated dataset in one transaction. Safe to run repeatedly.</summary>
internal static class DatabaseSeeder
{
    public static async Task<SeedOutcome> SeedAsync(RedlineDbContext db, SeedDataset data, bool reset, TextWriter log, CancellationToken ct = default)
    {
        if (reset)
        {
            log.WriteLine("--reset: dropping the database.");
            await db.Database.EnsureDeletedAsync(ct);
        }

        log.WriteLine("Applying migrations…");
        await db.Database.MigrateAsync(ct);

        var existing = await db.SeedRuns.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            bool same = existing.Seed == data.Settings.Seed
                && existing.Weeks == data.Settings.Weeks
                && existing.AsOfDate == data.AsOfDate
                && existing.GeneratorVersion == SeasonGenerator.Version;
            if (same)
            {
                return SeedOutcome.AlreadySeeded;
            }
            log.WriteLine($"Database was seeded with seed {existing.Seed}, {existing.Weeks} weeks, as-of {existing.AsOfDate:yyyy-MM-dd}, generator v{existing.GeneratorVersion}.");
            return SeedOutcome.Conflict;
        }
        if (await db.Athletes.AnyAsync(ct))
        {
            log.WriteLine("Database has athletes but no seed record.");
            return SeedOutcome.Conflict;
        }

        log.WriteLine("Writing dataset…");
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        db.Add(data.Club);
        db.Add(data.Squad);
        db.AddRange(data.Athletes);
        db.AddRange(data.Guardians);
        db.AddRange(data.ConsentRecords);
        db.AddRange(data.GrowthMeasurements);
        db.AddRange(data.OnboardingProgress);
        db.AddRange(data.Devices);
        db.AddRange(data.BaselineTests);
        db.AddRange(data.Sessions);
        db.AddRange(data.Participations);
        db.AddRange(data.GpsSummaries);
        db.AddRange(data.WellnessEntries);
        db.AddRange(data.HrvReadings);
        db.AddRange(data.CmjTests);
        db.AddRange(data.Injuries);
        db.AddRange(data.RtpCases);
        db.AddRange(data.RtpCriteria);
        db.AddRange(data.ThresholdConfigs);
        db.AddRange(data.PlannedSessions);
        db.Add(data.CreateSeedRun(DateTime.UtcNow));
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
        return SeedOutcome.Seeded;
    }
}
