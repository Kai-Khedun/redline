namespace Redline.Domain;

/// <summary>An onboarding/periodic physical test. <see cref="Value"/> is null while the test is only scheduled.</summary>
public class BaselineTest
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public BaselineTestType TestType { get; set; }
    public double? Value { get; set; }
    /// <summary>Unit of <see cref="Value"/>: "cm", "s", "m/s", "km/h", "m", "bpm" or "ms".</summary>
    public required string Unit { get; set; }
    /// <summary>Test date, or the booked date when <see cref="State"/> is Scheduled.</summary>
    public DateOnly TestedOn { get; set; }
    public BaselineTestState State { get; set; }
    public string? Notes { get; set; }
}

/// <summary>
/// Daily wellness check-in (McLean-style, 5 items, 1–5, higher = better), collected on waking
/// or ~30 min before training. Raw answers are role-gated: coaches only see the composite status.
/// </summary>
public class WellnessEntry
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public DateOnly Date { get; set; }
    public WellnessScale Scale { get; set; } = WellnessScale.McLean1To5HigherIsBetter;
    public int Fatigue { get; set; }
    public int Sleep { get; set; }
    public int Soreness { get; set; }
    public int Stress { get; set; }
    public int Mood { get; set; }
    public double? SleepHours { get; set; }
}

/// <summary>
/// Morning HRV (seated, 1–5 min, on waking). <see cref="LnRmssd"/> = ln(<see cref="RmssdMs"/>) is a
/// database-computed column, so it can never disagree with the raw value.
/// </summary>
public class HrvReading
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public DateOnly Date { get; set; }
    public double RmssdMs { get; set; }
    public double LnRmssd { get; set; }
    public int? RestingHr { get; set; }
}

/// <summary>
/// Countermovement jump. Report jump height and RSImod only (FT:CT is redundant, r ≈ 0.94; McMahon et al. 2018).
/// RSImod = jump height (m) / time to take-off (s), so its unit is m/s.
/// One row per test session: the values are the mean of the best 2 of 3 trials (the average is more sensitive
/// than the highest jump; Claudino et al. 2017).
/// </summary>
public class CmjTest
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public DateOnly Date { get; set; }
    public double JumpHeightCm { get; set; }
    public double? RsiMod { get; set; }
}
