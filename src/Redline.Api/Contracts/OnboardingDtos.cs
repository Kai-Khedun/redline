namespace Redline.Api.Contracts;

// ---- Staff side

/// <summary>Create a fresh invite link for an athlete (revokes their previous link).</summary>
public sealed record CreateInviteDto(int AthleteId);

/// <summary>A magic link. In the demo it works locally without email; the token is shown once.</summary>
/// <param name="Link">Relative link, e.g. /join/abc…</param>
public sealed record InviteLinkDto(int AthleteId, string Link, DateTime ExpiresUtc);

/// <summary>One athlete in the onboarding tracker.</summary>
/// <param name="Missing">What's still to do, in plain words.</param>
/// <param name="MedicalReview">"Needed" or "Cleared" after a heart "yes" on the health screen; for the medical team only (null otherwise).</param>
public sealed record TrackerRowDto(int AthleteId, string Name, int ShirtNumber, bool IsMinor, IReadOnlyList<StepStateDto> Steps, string? Missing, bool Complete,
    string? MedicalReview);

/// <summary>The latest health screen, for the medical team.</summary>
/// <param name="Availability">Available, NoScreen or NotConsented (then only the review state is given).</param>
/// <param name="MedicalReview">None, Needed or Cleared.</param>
public sealed record HealthScreenViewDto(int AthleteId, string Availability, DateTime? CompletedUtc, string MedicalReview,
    IReadOnlyList<HealthAnswerDto> Answers, IReadOnlyList<ReportedInjuryDto> Injuries);

/// <summary>One answer; heart questions are marked.</summary>
public sealed record HealthAnswerDto(string Question, bool Answer, bool Cardiac);

/// <summary>A step and its state.</summary>
public sealed record StepStateDto(string Step, string State);

// ---- Athlete side (/join/:token)

/// <summary>Everything the athlete's onboarding needs.</summary>
/// <param name="ConsentVersion">Version of the privacy notice in force.</param>
/// <param name="NextStep">First step still to do, or null when everything is done.</param>
/// <param name="Consent">Current choices, pending guardian confirmations and the guardian on file.</param>
/// <param name="HealthAllowed">Health &amp; medical consent is active, so the health screen can be filled in.</param>
/// <param name="DeviceAllowed">GPS &amp; performance consent is active, so a vest can be paired.</param>
/// <param name="WellnessAllowed">HRV &amp; wellness consent is active, so the morning check-in can be set up.</param>
/// <param name="MedicalReviewOpen">A heart "yes" is waiting for the doctor: maximal tests can only be scheduled.</param>
public sealed record OnboardingDto(
    string FirstName,
    string ClubName,
    int AgeYears,
    bool IsMinor,
    string ConsentVersion,
    IReadOnlyList<StepStateDto> Steps,
    string? NextStep,
    ConsentStateDto Consent,
    ProfileDto Profile,
    bool HealthAllowed,
    DateTime? HealthCompletedUtc,
    IReadOnlyList<BaselineDto> Baselines,
    bool DeviceAllowed,
    string? DeviceSerial,
    bool WellnessAllowed,
    string? CheckInReminder,
    bool MedicalReviewOpen,
    string Today);

/// <summary>Consent as it stands.</summary>
/// <param name="Choices">One entry per consent type.</param>
/// <param name="Guardian">The guardian on file (under-18s).</param>
/// <param name="GuardianLink">A guardian link created by this request (demo: shown instead of emailed).</param>
public sealed record ConsentStateDto(IReadOnlyList<ConsentChoiceDto> Choices, GuardianDto? Guardian, string? GuardianLink);

/// <summary>One consent type.</summary>
/// <param name="Granted">Active now.</param>
/// <param name="Pending">An under-18's request waiting for the guardian.</param>
/// <param name="GivenBy">Self or Guardian, for the latest decision; null if never asked.</param>
/// <param name="Since">When the latest decision was recorded.</param>
public sealed record ConsentChoiceDto(string Type, bool Granted, bool Pending, string? GivenBy, DateTime? Since);

/// <summary>A parent or guardian.</summary>
public sealed record GuardianDto(string Name, string Email, string Relationship);

/// <summary>Profile.</summary>
public sealed record ProfileDto(string Position, string PositionLabel, DateOnly DateOfBirth, string DominantFoot, double HeightCm, double MassKg);

/// <summary>One baseline test.</summary>
/// <param name="ConsentType">Which consent covers it (GpsPerformance or HrvWellness).</param>
/// <param name="Allowed">That consent is active.</param>
/// <param name="State">Completed, Scheduled, or null if not done.</param>
public sealed record BaselineDto(string Type, string Unit, string ConsentType, bool Allowed, string? State, double? Value, DateOnly? Date);

/// <summary>The athlete's consent choices. Under-18s also give a guardian if none is on file.</summary>
public sealed record ConsentChoicesDto(IReadOnlyDictionary<string, bool> Choices, GuardianDto? Guardian);

/// <summary>Profile answers.</summary>
public sealed record ProfileUpdateDto(string Position, DateOnly DateOfBirth, string DominantFoot, double HeightCm, double MassKg);

/// <summary>Health screen answers and earlier injuries from the body map.</summary>
public sealed record HealthScreenDto(IReadOnlyDictionary<string, bool> Answers, IReadOnlyList<ReportedInjuryDto> Injuries);

/// <summary>An earlier injury.</summary>
public sealed record ReportedInjuryDto(string BodyRegion, string Side, int Year, string Kind);

/// <summary>Baseline results or scheduled dates; under-18s may also give their standing height.</summary>
public sealed record BaselinesUpdateDto(IReadOnlyList<BaselineEntryDto> Tests, double? StandingHeightCm);

/// <summary>One test: a value (done today) or a date it is scheduled for.</summary>
public sealed record BaselineEntryDto(string Type, double? Value, DateOnly? ScheduledOn);

/// <summary>Pair a GPS vest by its serial.</summary>
public sealed record DevicePairDto(string Serial);

/// <summary>Daily check-in reminder time, "HH:mm".</summary>
public sealed record CheckInSetupDto(string Reminder);

/// <summary>The Athlete Card.</summary>
/// <param name="Overall">Mean of the rated qualities, or null with fewer than 3 rated.</param>
/// <param name="ReferenceNote">What the ratings are compared with.</param>
/// <param name="Minted">The card step is complete.</param>
public sealed record MintCardDto(string Name, int ShirtNumber, string PositionLabel, string ClubName, int? Overall, IReadOnlyList<CardQualityDto> Qualities, string ReferenceNote, bool Minted);

/// <summary>One quality on the card.</summary>
/// <param name="Percentile">0–100 against the reference, or null.</param>
/// <param name="Verified">False when the reference mean or SD is our assumption.</param>
/// <param name="Missing">What test would rate it.</param>
public sealed record CardQualityDto(string Quality, int? Rating, string? Test, double? Value, string? Unit, double? Percentile, string? Reference, bool? Verified, string? Missing);

// ---- Guardian side (/guardian/:token)

/// <summary>What a guardian is asked to confirm.</summary>
public sealed record GuardianViewDto(string AthleteFirstName, string ClubName, string GuardianName, string ConsentVersion, IReadOnlyList<ConsentChoiceDto> Choices);

/// <summary>The guardian's decision per consent type.</summary>
public sealed record GuardianDecisionDto(IReadOnlyDictionary<string, bool> Decisions);
