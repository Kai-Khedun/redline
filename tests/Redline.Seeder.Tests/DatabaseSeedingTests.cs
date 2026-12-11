using Microsoft.EntityFrameworkCore;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Seeder.Generation;
using Testcontainers.PostgreSql;

namespace Redline.Seeder.Tests;

/// <summary>
/// Migrations + seeding against a real PostgreSQL (Testcontainers, needs Docker).
/// Proves the DoD "docker compose up gives a seeded DB" at the code level, including computed columns and constraints.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DatabaseSeedingTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private RedlineDbContext NewContext() => DependencyInjection.CreateContext(_postgres.GetConnectionString());

    [Fact]
    public async Task Seeds_the_full_dataset_and_is_idempotent()
    {
        var data = Generated.Default;

        await using (var db = NewContext())
        {
            Assert.Equal(SeedOutcome.Seeded, await DatabaseSeeder.SeedAsync(db, data, reset: false, TextWriter.Null));
        }

        await using (var db = NewContext())
        {
            Assert.Equal(data.Athletes.Count, await db.Athletes.CountAsync());
            Assert.Equal(data.Sessions.Count, await db.Sessions.CountAsync());
            Assert.Equal(data.Participations.Count, await db.SessionParticipations.CountAsync());
            Assert.Equal(data.GpsSummaries.Count, await db.GpsSummaries.CountAsync());
            Assert.Equal(data.WellnessEntries.Count, await db.WellnessEntries.CountAsync());
            Assert.Equal(data.HrvReadings.Count, await db.HrvReadings.CountAsync());
            Assert.Equal(data.CmjTests.Count, await db.CmjTests.CountAsync());
            Assert.Equal(data.ConsentRecords.Count, await db.ConsentRecords.CountAsync());
            Assert.Equal(data.Injuries.Count, await db.Injuries.CountAsync());

            var run = await db.SeedRuns.SingleAsync();
            Assert.Equal(new DateOnly(2026, 12, 9), run.AsOfDate);
            Assert.True(run.IsSynthetic);
            Assert.True(await db.Athletes.AllAsync(a => a.IsSynthetic));
        }

        await using (var db = NewContext())
        {
            // A second run with the same settings changes nothing.
            Assert.Equal(SeedOutcome.AlreadySeeded, await DatabaseSeeder.SeedAsync(db, data, reset: false, TextWriter.Null));
            Assert.Equal(data.Athletes.Count, await db.Athletes.CountAsync());
        }

        await using (var db = NewContext())
        {
            // Different settings never silently overwrite existing data.
            var other = SeasonGenerator.Generate(GeneratorSettings.Default with { Seed = 7 });
            Assert.Equal(SeedOutcome.Conflict, await DatabaseSeeder.SeedAsync(db, other, reset: false, TextWriter.Null));
        }
    }

    [Fact]
    public async Task Database_computes_srpe_load_and_ln_rmssd()
    {
        await using (var db = NewContext())
        {
            await DatabaseSeeder.SeedAsync(db, Generated.Default, reset: false, TextWriter.Null);
        }
        await using var check = NewContext();

        var participations = await check.SessionParticipations.AsNoTracking().ToListAsync();
        Assert.All(participations, p => Assert.Equal(p.Rpe * p.DurationMin, p.SrpeLoad));
        Assert.Contains(participations, p => p.Rpe is null && p.SrpeLoad is null);

        var hrv = await check.HrvReadings.AsNoTracking().ToListAsync();
        Assert.All(hrv, h => Assert.Equal(Math.Log(h.RmssdMs), h.LnRmssd, 9));
    }

    [Fact]
    public async Task Constraints_reject_impossible_values_and_consent_is_append_only()
    {
        await using (var db = NewContext())
        {
            await DatabaseSeeder.SeedAsync(db, Generated.Default, reset: false, TextWriter.Null);
        }

        await using (var db = NewContext())
        {
            var athlete = await db.Athletes.FirstAsync();
            db.WellnessEntries.Add(new WellnessEntry { AthleteId = athlete.Id, Date = new DateOnly(2030, 1, 1), Fatigue = 6, Sleep = 3, Soreness = 3, Stress = 3, Mood = 3 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = NewContext())
        {
            var session = await db.Sessions.FirstAsync();
            var athlete = await db.Athletes.FirstAsync();
            // 12.5 m/s = 45 km/h: a tracking error, not a footballer.
            db.GpsSummaries.Add(new GpsSummary { SessionId = session.Id, AthleteId = athlete.Id, TotalDistanceM = 100, MaxSpeedMs = 12.5, SampleRateHz = 10 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = NewContext())
        {
            var consent = await db.ConsentRecords.FirstAsync();
            consent.Granted = !consent.Granted;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
}
