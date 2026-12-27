using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redline.Domain;

namespace Redline.Infrastructure;

// One configuration per entity. Check constraints keep impossible values out of the database,
// so a bug in the seeder or an endpoint fails loudly instead of producing a fake flag.

internal sealed class AthleteConfig : IEntityTypeConfiguration<Athlete>
{
    public void Configure(EntityTypeBuilder<Athlete> e)
    {
        e.Ignore(a => a.FullName);
        e.Property(a => a.FirstName).HasMaxLength(64);
        e.Property(a => a.LastName).HasMaxLength(64);
        e.Property(a => a.PositionLabel).HasMaxLength(8);
        e.HasIndex(a => new { a.SquadId, a.ShirtNumber }).IsUnique();
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Athlete_HeightCm", "\"HeightCm\" BETWEEN 120 AND 230");
            t.HasCheckConstraint("CK_Athlete_MassKg", "\"MassKg\" BETWEEN 35 AND 150");
            t.HasCheckConstraint("CK_Athlete_ShirtNumber", "\"ShirtNumber\" BETWEEN 1 AND 99");
        });
    }
}

internal sealed class ConsentRecordConfig : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> e)
    {
        e.Property(c => c.Version).HasMaxLength(16);
        e.HasIndex(c => new { c.AthleteId, c.ConsentType, c.TimestampUtc });
        e.HasOne(c => c.Guardian).WithMany().OnDelete(DeleteBehavior.Restrict);
        // A guardian decision must name the guardian; a self decision must not.
        e.ToTable(t => t.HasCheckConstraint(
            "CK_ConsentRecord_Guardian",
            "(\"GivenBy\" = 'Guardian' AND \"GuardianId\" IS NOT NULL) OR (\"GivenBy\" = 'Self' AND \"GuardianId\" IS NULL)"));
    }
}

internal sealed class GrowthMeasurementConfig : IEntityTypeConfiguration<GrowthMeasurement>
{
    public void Configure(EntityTypeBuilder<GrowthMeasurement> e)
    {
        e.Property(g => g.Source).HasMaxLength(96);
        e.HasIndex(g => new { g.AthleteId, g.Date });
        e.ToTable(t => t.HasCheckConstraint("CK_Growth_HeightCm", "\"StandingHeightCm\" BETWEEN 100 AND 230"));
    }
}

internal sealed class OnboardingProgressConfig : IEntityTypeConfiguration<OnboardingProgress>
{
    public void Configure(EntityTypeBuilder<OnboardingProgress> e)
    {
        e.HasKey(o => new { o.AthleteId, o.Step });
    }
}

internal sealed class DeviceConfig : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> e)
    {
        e.Property(d => d.Serial).HasMaxLength(32);
        e.HasIndex(d => d.Serial).IsUnique();
        e.Property(d => d.KeyHash).HasMaxLength(64);
        e.HasIndex(d => d.KeyHash).IsUnique();
        e.HasOne(d => d.Athlete).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class BaselineTestConfig : IEntityTypeConfiguration<BaselineTest>
{
    public void Configure(EntityTypeBuilder<BaselineTest> e)
    {
        e.Property(b => b.Unit).HasMaxLength(8);
        e.HasIndex(b => new { b.AthleteId, b.TestType, b.TestedOn });
        e.ToTable(t => t.HasCheckConstraint(
            "CK_BaselineTest_ValueState",
            "(\"State\" = 'Completed' AND \"Value\" IS NOT NULL) OR (\"State\" = 'Scheduled' AND \"Value\" IS NULL)"));
    }
}

internal sealed class SessionConfig : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> e)
    {
        e.Property(s => s.Title).HasMaxLength(96);
        e.Property(s => s.Opponent).HasMaxLength(64);
        e.HasIndex(s => new { s.SquadId, s.Date });
    }
}

internal sealed class SessionParticipationConfig : IEntityTypeConfiguration<SessionParticipation>
{
    public void Configure(EntityTypeBuilder<SessionParticipation> e)
    {
        e.HasIndex(p => new { p.SessionId, p.AthleteId }).IsUnique();
        e.HasIndex(p => p.AthleteId);
        e.HasOne<VestImport>().WithMany().HasForeignKey(p => p.VestImportId).OnDelete(DeleteBehavior.SetNull);
        // sRPE load (Foster et al. 2001) = RPE × duration. Computed by PostgreSQL so it can never drift.
        e.Property(p => p.SrpeLoad).HasComputedColumnSql("\"Rpe\" * \"DurationMin\"", stored: true);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Participation_Rpe", "\"Rpe\" IS NULL OR \"Rpe\" BETWEEN 0 AND 10");
            t.HasCheckConstraint("CK_Participation_DurationMin", "\"DurationMin\" BETWEEN 1 AND 240");
        });
    }
}

internal sealed class GpsSummaryConfig : IEntityTypeConfiguration<GpsSummary>
{
    public void Configure(EntityTypeBuilder<GpsSummary> e)
    {
        e.HasIndex(g => new { g.SessionId, g.AthleteId }).IsUnique();
        e.HasIndex(g => g.AthleteId);
        e.HasOne<VestImport>().WithMany().HasForeignKey(g => g.VestImportId).OnDelete(DeleteBehavior.SetNull);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Gps_Distances",
                "\"TotalDistanceM\" >= 0 AND \"HsrDistanceM\" >= 0 AND \"SprintDistanceM\" >= 0 " +
                "AND \"HsrDistanceM\" + \"SprintDistanceM\" <= \"TotalDistanceM\"");
            t.HasCheckConstraint("CK_Gps_Counts", "\"Accels\" >= 0 AND \"Decels\" >= 0");
            // Anything at or above 12 m/s (43.2 km/h) is a tracking error, not a footballer.
            t.HasCheckConstraint("CK_Gps_MaxSpeedMs", "\"MaxSpeedMs\" >= 0 AND \"MaxSpeedMs\" < 12");
            t.HasCheckConstraint("CK_Gps_SampleRate", "\"SampleRateHz\" > 0");
        });
    }
}

internal sealed class WellnessEntryConfig : IEntityTypeConfiguration<WellnessEntry>
{
    public void Configure(EntityTypeBuilder<WellnessEntry> e)
    {
        e.HasIndex(w => new { w.AthleteId, w.Date }).IsUnique();
        e.ToTable(t =>
        {
            foreach (var item in new[] { "Fatigue", "Sleep", "Soreness", "Stress", "Mood" })
            {
                t.HasCheckConstraint($"CK_Wellness_{item}", $"\"{item}\" BETWEEN 1 AND 5");
            }
            t.HasCheckConstraint("CK_Wellness_SleepHours", "\"SleepHours\" IS NULL OR \"SleepHours\" BETWEEN 0 AND 16");
        });
    }
}

internal sealed class HrvReadingConfig : IEntityTypeConfiguration<HrvReading>
{
    public void Configure(EntityTypeBuilder<HrvReading> e)
    {
        e.HasIndex(h => new { h.AthleteId, h.Date }).IsUnique();
        // lnRMSSD is the analysed value (Buchheit 2014; AIS 2023). Computed by PostgreSQL from the raw RMSSD.
        e.Property(h => h.LnRmssd).HasComputedColumnSql("ln(\"RmssdMs\")", stored: true);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Hrv_RmssdMs", "\"RmssdMs\" > 0 AND \"RmssdMs\" < 400");
            t.HasCheckConstraint("CK_Hrv_RestingHr", "\"RestingHr\" IS NULL OR \"RestingHr\" BETWEEN 25 AND 120");
        });
    }
}

internal sealed class CmjTestConfig : IEntityTypeConfiguration<CmjTest>
{
    public void Configure(EntityTypeBuilder<CmjTest> e)
    {
        e.HasIndex(c => new { c.AthleteId, c.Date });
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Cmj_JumpHeightCm", "\"JumpHeightCm\" > 0 AND \"JumpHeightCm\" < 100");
            t.HasCheckConstraint("CK_Cmj_RsiMod", "\"RsiMod\" IS NULL OR (\"RsiMod\" > 0 AND \"RsiMod\" < 2)");
        });
    }
}

internal sealed class InjuryConfig : IEntityTypeConfiguration<Injury>
{
    public void Configure(EntityTypeBuilder<Injury> e)
    {
        e.Property(i => i.BodyRegion).HasMaxLength(64);
        e.Property(i => i.Type).HasMaxLength(96);
        e.Property(i => i.Mechanism).HasMaxLength(128);
        e.Property(i => i.Notes).HasMaxLength(2000);
        e.HasOne(i => i.RtpCase).WithOne(r => r.Injury).HasForeignKey<RtpCase>(r => r.InjuryId);
    }
}

internal sealed class RecordedRunConfig : IEntityTypeConfiguration<RecordedRun>
{
    public void Configure(EntityTypeBuilder<RecordedRun> e)
    {
        e.Property(r => r.Name).HasMaxLength(60);
        e.Property(r => r.Source).HasMaxLength(8);
        e.Property(r => r.ResultJson).HasColumnType("text").HasMaxLength(int.MaxValue);
        e.HasOne(r => r.Athlete).WithMany().HasForeignKey(r => r.AthleteId);
        e.HasIndex(r => new { r.AthleteId, r.CreatedUtc });
    }
}

internal sealed class RtpCaseConfig : IEntityTypeConfiguration<RtpCase>
{
    public void Configure(EntityTypeBuilder<RtpCase> e)
    {
        // Sign-offs name the account (an email, up to 96 characters, like the audit log's actor).
        e.Property(r => r.PhysioSignOffBy).HasMaxLength(96);
        e.Property(r => r.PerformanceSignOffBy).HasMaxLength(96);
        e.Property(r => r.PhysioSignOffNote).HasMaxLength(500);
        e.Property(r => r.PerformanceSignOffNote).HasMaxLength(500);
        e.Property(r => r.PhysioPlayerView).HasMaxLength(16);
        e.Property(r => r.PerformancePlayerView).HasMaxLength(16);
        // Return to performance is a shared human decision: both sign-offs must exist.
        e.ToTable(t => t.HasCheckConstraint(
            "CK_RtpCase_SharedSignOff",
            "\"Stage\" <> 'ReturnToPerformance' OR (\"PhysioSignOffUtc\" IS NOT NULL AND \"PerformanceSignOffUtc\" IS NOT NULL)"));
    }
}

internal sealed class ThresholdConfigConfig : IEntityTypeConfiguration<ThresholdConfig>
{
    public void Configure(EntityTypeBuilder<ThresholdConfig> e)
    {
        e.Property(t => t.Key).HasMaxLength(64);
        e.HasIndex(t => new { t.SquadId, t.Key }).IsUnique();
    }
}

internal sealed class PlannedSessionConfig : IEntityTypeConfiguration<PlannedSession>
{
    public void Configure(EntityTypeBuilder<PlannedSession> e)
    {
        e.Property(p => p.TemplateKey).HasMaxLength(48);
        e.HasIndex(p => new { p.SquadId, p.Date });
    }
}

internal sealed class AuditLogConfig : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> e)
    {
        e.Property(a => a.Actor).HasMaxLength(96);
        e.Property(a => a.Role).HasMaxLength(32);
        e.Property(a => a.Action).HasMaxLength(48);
        e.Property(a => a.Entity).HasMaxLength(48);
        e.Property(a => a.EntityId).HasMaxLength(48);
        e.HasIndex(a => a.TimestampUtc);
    }
}

internal sealed class SeedRunConfig : IEntityTypeConfiguration<SeedRun>
{
    public void Configure(EntityTypeBuilder<SeedRun> e)
    {
        e.Property(s => s.GeneratorVersion).HasMaxLength(32);
    }
}

internal sealed class OnboardingInviteConfig : IEntityTypeConfiguration<OnboardingInvite>
{
    public void Configure(EntityTypeBuilder<OnboardingInvite> e)
    {
        e.Property(i => i.TokenHash).HasMaxLength(64);
        e.HasIndex(i => i.TokenHash).IsUnique();
        e.HasIndex(i => new { i.AthleteId, i.Kind });
        e.HasOne(i => i.Guardian).WithMany().OnDelete(DeleteBehavior.Restrict);
        // A guardian link names the guardian; an athlete link doesn't.
        e.ToTable(t => t.HasCheckConstraint(
            "CK_OnboardingInvite_Guardian",
            "(\"Kind\" = 'Guardian' AND \"GuardianId\" IS NOT NULL) OR (\"Kind\" = 'Athlete' AND \"GuardianId\" IS NULL)"));
    }
}

internal sealed class ConsentRequestConfig : IEntityTypeConfiguration<ConsentRequest>
{
    public void Configure(EntityTypeBuilder<ConsentRequest> e)
    {
        e.Property(c => c.Version).HasMaxLength(16);
        e.HasIndex(c => new { c.AthleteId, c.ConsentType, c.ResolvedUtc });
        e.ToTable(t => t.HasCheckConstraint(
            "CK_ConsentRequest_Resolved",
            "(\"ResolvedUtc\" IS NULL AND \"Approved\" IS NULL) OR (\"ResolvedUtc\" IS NOT NULL AND \"Approved\" IS NOT NULL)"));
    }
}

internal sealed class HealthScreenConfig : IEntityTypeConfiguration<HealthScreen>
{
    public void Configure(EntityTypeBuilder<HealthScreen> e)
    {
        e.HasIndex(h => new { h.AthleteId, h.CompletedUtc });
        e.HasMany(h => h.Answers).WithOne().HasForeignKey(a => a.HealthScreenId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(h => h.PreviousInjuries).WithOne().HasForeignKey(i => i.HealthScreenId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class HealthScreenAnswerConfig : IEntityTypeConfiguration<HealthScreenAnswer>
{
    public void Configure(EntityTypeBuilder<HealthScreenAnswer> e)
    {
        e.ToTable("HealthScreenAnswers");
        e.Property(a => a.QuestionKey).HasMaxLength(48);
    }
}

internal sealed class ReportedInjuryConfig : IEntityTypeConfiguration<ReportedInjury>
{
    public void Configure(EntityTypeBuilder<ReportedInjury> e)
    {
        e.Property(i => i.BodyRegion).HasMaxLength(32);
        e.ToTable("ReportedInjuries", t => t.HasCheckConstraint("CK_ReportedInjury_Year", "\"Year\" BETWEEN 1990 AND 2100"));
    }
}

internal sealed class AppUserConfig : IEntityTypeConfiguration<Identity.AppUser>
{
    public void Configure(EntityTypeBuilder<Identity.AppUser> e)
    {
        e.Property(u => u.DisplayName).HasMaxLength(64);
        // One login per athlete; deleting an athlete with a login is refused rather than leaving an orphan account.
        e.HasOne(u => u.Athlete).WithMany().HasForeignKey(u => u.AthleteId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(u => u.AthleteId).IsUnique().HasFilter("\"AthleteId\" IS NOT NULL");
    }
}

internal sealed class AppRoleConfig : IEntityTypeConfiguration<Microsoft.AspNetCore.Identity.IdentityRole<int>>
{
    public void Configure(EntityTypeBuilder<Microsoft.AspNetCore.Identity.IdentityRole<int>> e) => e.HasData(Identity.AppRoles.Seed);
}
