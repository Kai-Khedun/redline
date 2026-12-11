namespace Redline.Domain;

/// <summary>
/// Medical record: POPIA s26 special personal information. Only Physio/Medical and Head of Performance
/// may read it (s32 duty of confidentiality), and every read is written to <see cref="AuditLog"/>.
/// </summary>
public class Injury
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public DateOnly DateOfInjury { get; set; }
    public required string BodyRegion { get; set; }
    public required string Type { get; set; }
    public InjurySeverity Severity { get; set; }
    public required string Mechanism { get; set; }
    public DateOnly? ExpectedReturn { get; set; }
    /// <summary>Date the athlete was cleared for full match availability; null while the case is open.</summary>
    public DateOnly? ReturnedOn { get; set; }
    public string? Notes { get; set; }

    public RtpCase? RtpCase { get; set; }
}

/// <summary>
/// Return-to-play case. Moving to <see cref="RtpStage.ReturnToPerformance"/> needs a shared human sign-off
/// (physio + head of performance), never an automatic decision.
/// </summary>
public class RtpCase
{
    public int Id { get; set; }
    public int InjuryId { get; set; }
    public Injury Injury { get; set; } = null!;
    public RtpStage Stage { get; set; }
    public DateOnly StageEnteredOn { get; set; }
    public string? PhysioSignOffBy { get; set; }
    public DateTime? PhysioSignOffUtc { get; set; }
    public string? PerformanceSignOffBy { get; set; }
    public DateTime? PerformanceSignOffUtc { get; set; }

    public List<RtpCriterion> Criteria { get; set; } = [];
}

/// <summary>
/// A staff-set RTP criterion. Live values are computed on read by Redline.Analytics;
/// <see cref="CurrentValue"/> and <see cref="Met"/> are only a cached snapshot, never the source of truth.
/// </summary>
public class RtpCriterion
{
    public int Id { get; set; }
    public int RtpCaseId { get; set; }
    public RtpCase RtpCase { get; set; } = null!;
    public RtpMetric Metric { get; set; }
    public CriterionOperator Operator { get; set; }
    /// <summary>Target in percent, e.g. 90 for "≥ 90% of baseline".</summary>
    public double Target { get; set; }
    public double? CurrentValue { get; set; }
    public bool? Met { get; set; }
}

/// <summary>Configurable threshold, e.g. "Gps.HsrThresholdMs" = 5.5. Defaults come from AnalyticsDefaults.</summary>
public class ThresholdConfig
{
    public int Id { get; set; }
    public int SquadId { get; set; }
    public Squad Squad { get; set; } = null!;
    public required string Key { get; set; }
    public double Value { get; set; }
}

/// <summary>Append-only record of who viewed or changed health data (POPIA s19 security safeguards).</summary>
public class AuditLog
{
    public long Id { get; set; }
    public required string Actor { get; set; }
    public required string Role { get; set; }
    public required string Action { get; set; }
    public required string Entity { get; set; }
    public string? EntityId { get; set; }
    public DateTime TimestampUtc { get; set; }
}
