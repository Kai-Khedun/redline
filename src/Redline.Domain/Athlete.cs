namespace Redline.Domain;

public class Athlete
{
    public int Id { get; set; }
    public int SquadId { get; set; }
    public Squad Squad { get; set; } = null!;

    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public Position Position { get; set; }
    /// <summary>Detailed role label shown in the UI, e.g. "RB", "ST", "LW".</summary>
    public required string PositionLabel { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public DominantFoot DominantFoot { get; set; }
    public double HeightCm { get; set; }
    public double MassKg { get; set; }
    public int ShirtNumber { get; set; }
    public AvailabilityStatus Status { get; set; }
    /// <summary>The date the athlete joined this squad (mid-season call-ups start later).</summary>
    public DateOnly JoinedOn { get; set; }
    /// <summary>True for every generated athlete. Real people are never seeded.</summary>
    public bool IsSynthetic { get; set; }
    /// <summary>Preferred time for the daily check-in reminder (onboarding step 7), if set.</summary>
    public TimeOnly? CheckInReminder { get; set; }

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>Age in completed years on <paramref name="onDate"/>.</summary>
    public int AgeOn(DateOnly onDate)
    {
        int age = onDate.Year - DateOfBirth.Year;
        if (onDate < DateOfBirth.AddYears(age))
        {
            age--;
        }
        return age;
    }

    /// <summary>POPIA defines a child as under 18: guardian ("competent person") consent is required.</summary>
    public bool IsMinorOn(DateOnly onDate) => AgeOn(onDate) < 18;
}

/// <summary>Parent or guardian. Required when the athlete is under 18 (POPIA ss34–35).</summary>
public class Guardian
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public required string Name { get; set; }
    public required string Email { get; set; }
    public required string Relationship { get; set; }
}

/// <summary>
/// One consent decision. Append-only: a change of mind is a new row, never an update,
/// so the full history (version + timestamp) is kept. The latest row per type is the current state.
/// </summary>
public class ConsentRecord
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public ConsentType ConsentType { get; set; }
    public bool Granted { get; set; }
    /// <summary>Version of the privacy notice the decision was made against, e.g. "2026.1".</summary>
    public required string Version { get; set; }
    public DateTime TimestampUtc { get; set; }
    public ConsentGivenBy GivenBy { get; set; }
    public int? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }
}

/// <summary>
/// Standing height for the youth growth tracker (re-measure every 3–4 months). Measurements taken before the athlete
/// joined (e.g. academy records) keep their measurement <see cref="Date"/>, but <see cref="RecordedUtc"/> is when Redline
/// received them, which must be after health consent.
/// </summary>
public class GrowthMeasurement
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    /// <summary>Date the height was measured.</summary>
    public DateOnly Date { get; set; }
    public double StandingHeightCm { get; set; }
    /// <summary>Where the measurement came from, e.g. "Club measurement" or "Academy records, imported after guardian consent".</summary>
    public string? Source { get; set; }
    /// <summary>When the measurement entered Redline.</summary>
    public DateTime RecordedUtc { get; set; }
}

public class OnboardingProgress
{
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public OnboardingStep Step { get; set; }
    public OnboardingState State { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

public class Device
{
    public int Id { get; set; }
    public required string Serial { get; set; }
    public DeviceType Type { get; set; }
    public int? AthleteId { get; set; }
    public Athlete? Athlete { get; set; }
    public DateTime? PairedUtc { get; set; }
    /// <summary>Live trackers only: the SHA-256 of the tracker's key. The key itself is shown once and never stored.</summary>
    public string? KeyHash { get; set; }
}
