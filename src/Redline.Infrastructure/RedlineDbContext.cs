using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Redline.Domain;
using Redline.Infrastructure.Identity;

namespace Redline.Infrastructure;

/// <summary>The app's database, including the ASP.NET Core Identity tables (AspNetUsers, AspNetRoles, …) for sign-in.</summary>
public class RedlineDbContext(DbContextOptions<RedlineDbContext> options) : IdentityDbContext<AppUser, IdentityRole<int>, int>(options)
{
    public DbSet<Club> Clubs => Set<Club>();
    public DbSet<Squad> Squads => Set<Squad>();
    public DbSet<Athlete> Athletes => Set<Athlete>();
    public DbSet<Guardian> Guardians => Set<Guardian>();
    public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();
    public DbSet<GrowthMeasurement> GrowthMeasurements => Set<GrowthMeasurement>();
    public DbSet<OnboardingProgress> OnboardingProgress => Set<OnboardingProgress>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<BaselineTest> BaselineTests => Set<BaselineTest>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<SessionParticipation> SessionParticipations => Set<SessionParticipation>();
    public DbSet<GpsSummary> GpsSummaries => Set<GpsSummary>();
    public DbSet<VestImport> VestImports => Set<VestImport>();
    public DbSet<WellnessEntry> WellnessEntries => Set<WellnessEntry>();
    public DbSet<HrvReading> HrvReadings => Set<HrvReading>();
    public DbSet<CmjTest> CmjTests => Set<CmjTest>();
    public DbSet<Injury> Injuries => Set<Injury>();
    public DbSet<RtpCase> RtpCases => Set<RtpCase>();
    public DbSet<RtpCriterion> RtpCriteria => Set<RtpCriterion>();
    public DbSet<ThresholdConfig> ThresholdConfigs => Set<ThresholdConfig>();
    public DbSet<PlannedSession> PlannedSessions => Set<PlannedSession>();
    public DbSet<TrackingDataset> TrackingDatasets => Set<TrackingDataset>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<OnboardingInvite> OnboardingInvites => Set<OnboardingInvite>();
    public DbSet<ConsentRequest> ConsentRequests => Set<ConsentRequest>();
    public DbSet<HealthScreen> HealthScreens => Set<HealthScreen>();
    public DbSet<RecordedRun> RecordedRuns => Set<RecordedRun>();
    public DbSet<SeedRun> SeedRuns => Set<SeedRun>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Store every enum as its name so rows are readable in a SQL client.
        builder.Properties<Sport>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<Position>().HaveConversion<string>().HaveMaxLength(8);
        builder.Properties<DominantFoot>().HaveConversion<string>().HaveMaxLength(8);
        builder.Properties<AvailabilityStatus>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<ConsentType>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<ConsentGivenBy>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<OnboardingStep>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<OnboardingState>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<DeviceType>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<BaselineTestType>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<BaselineTestState>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<SessionType>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<MatchDayCode>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<DataQuality>().HaveConversion<string>().HaveMaxLength(8);
        builder.Properties<InjurySeverity>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<RtpStage>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<RtpMetric>().HaveConversion<string>().HaveMaxLength(48);
        builder.Properties<CriterionOperator>().HaveConversion<string>().HaveMaxLength(24);
        builder.Properties<TrackingSource>().HaveConversion<string>().HaveMaxLength(24);
        builder.Properties<WellnessScale>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<InviteKind>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<ReportedInjuryKind>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<BodySide>().HaveConversion<string>().HaveMaxLength(16);
        builder.Properties<string>().HaveMaxLength(256);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model); // the Identity tables
        model.ApplyConfigurationsFromAssembly(typeof(RedlineDbContext).Assembly);
    }

    /// <summary>Consent records and the audit log are append-only: updates and deletes are refused.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc cref="SaveChanges(bool)"/>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void GuardAppendOnly()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            bool appendOnly = entry.Entity is ConsentRecord or AuditLog;
            bool changed = entry.State is EntityState.Modified or EntityState.Deleted;
            if (appendOnly && changed)
            {
                throw new InvalidOperationException(
                    $"{entry.Entity.GetType().Name} rows are append-only. Add a new row instead of changing or deleting one.");
            }
        }
    }
}
