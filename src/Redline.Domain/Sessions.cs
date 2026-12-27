namespace Redline.Domain;

public class Session
{
    public int Id { get; set; }
    public int SquadId { get; set; }
    public Squad Squad { get; set; } = null!;
    public DateOnly Date { get; set; }
    public SessionType Type { get; set; }
    /// <summary>Microcycle day; null for individual rehab sessions.</summary>
    public MatchDayCode? MatchDayCode { get; set; }
    /// <summary>Short display title, e.g. "MD-3 High-intensity" or "Match vs Karoo Kestrels".</summary>
    public required string Title { get; set; }
    public int PlannedDurationMin { get; set; }
    public string? Opponent { get; set; }

    public List<SessionParticipation> Participations { get; set; } = [];
}

/// <summary>
/// One athlete in one session. Internal load is session-RPE (Foster et al. 2001):
/// SrpeLoad (AU) = Rpe (CR-10) × DurationMin. SrpeLoad is a database-computed column.
/// Rpe is null when the athlete trained but did not submit a rating: that is missing data, not zero load.
/// </summary>
public class SessionParticipation
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    /// <summary>Minutes the athlete took part (match: minutes played).</summary>
    public int DurationMin { get; set; }
    /// <summary>CR-10 rating collected ~30 min after the session (0–10).</summary>
    public int? Rpe { get; set; }
    /// <summary>Rpe × DurationMin in arbitrary units (AU). Computed by the database.</summary>
    public int? SrpeLoad { get; set; }
    /// <summary>The vest import that added this row, so it can be undone; null when it came another way.</summary>
    public int? VestImportId { get; set; }
}

/// <summary>One import of a squad's vest recordings. Undoing it takes out exactly what it added.</summary>
public class VestImport
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    /// <summary>The session didn't exist before this import.</summary>
    public bool CreatedSession { get; set; }
    public required string ImportedBy { get; set; }
    public DateTime ImportedUtc { get; set; }
}

/// <summary>
/// External load for one athlete in one session (GPS vest or optical tracking).
/// Thresholds, sample rate and minimum effort durations are stored with every row because they all change the numbers.
/// </summary>
public class GpsSummary
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;

    public double TotalDistanceM { get; set; }
    /// <summary>Distance between the HSR and sprint thresholds (19.8–25.2 km/h by default). Sprint distance is not included.</summary>
    public double HsrDistanceM { get; set; }
    /// <summary>Distance above the sprint threshold (&gt; 25.2 km/h by default).</summary>
    public double SprintDistanceM { get; set; }
    /// <summary>High-intensity accelerations (&gt; +3 m/s² by default).</summary>
    public int Accels { get; set; }
    /// <summary>High-intensity decelerations (&lt; −3 m/s² by default).</summary>
    public int Decels { get; set; }
    /// <summary>Peak smoothed speed in m/s.</summary>
    public double MaxSpeedMs { get; set; }
    /// <summary>Vendor accelerometer metric (100 Hz IMU). Never computed from positions; null unless imported.</summary>
    public double? PlayerLoad { get; set; }

    public double SampleRateHz { get; set; }
    /// <summary>Minimum dwell time above the HSR threshold for an effort to count (s).</summary>
    public double MinEffortDurationS { get; set; }
    /// <summary>Minimum dwell time above the sprint threshold for an effort to count (s).</summary>
    public double SprintMinEffortDurationS { get; set; }
    /// <summary>Minimum duration of an acceleration/deceleration effort (s).</summary>
    public double AccelMinDurationS { get; set; }
    public double HsrThresholdMs { get; set; }
    public double SprintThresholdMs { get; set; }
    public double AccelThresholdMs2 { get; set; }
    /// <summary>Deceleration threshold (negative, m/s²).</summary>
    public double DecelThresholdMs2 { get; set; }
    public DataQuality DataQuality { get; set; }
    /// <summary>The vest import that added this row, so it can be undone; null when it came another way.</summary>
    public int? VestImportId { get; set; }
}

/// <summary>A session in the What-If planner (future). AthleteId null = whole squad.</summary>
public class PlannedSession
{
    public int Id { get; set; }
    public int SquadId { get; set; }
    public Squad Squad { get; set; } = null!;
    public int? AthleteId { get; set; }
    public Athlete? Athlete { get; set; }
    public DateOnly Date { get; set; }
    public required string TemplateKey { get; set; }
    public int ExpectedSrpe { get; set; }
    public double ExpectedHsrM { get; set; }
}

/// <summary>Tracking frames live in files under data/tracking, not in rows.</summary>
public class TrackingDataset
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public TrackingSource Source { get; set; }
    public required string FilePath { get; set; }
    public double FrameRateHz { get; set; }
    public double PitchLengthM { get; set; }
    public double PitchWidthM { get; set; }
}
