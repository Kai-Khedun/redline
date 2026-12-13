namespace Redline.Domain;

/// <summary>Who an onboarding link is for.</summary>
public enum InviteKind
{
    /// <summary>The athlete's own onboarding (/join/:token).</summary>
    Athlete,
    /// <summary>A parent or guardian confirming consent for an under-18 athlete (/guardian/:token).</summary>
    Guardian,
}

/// <summary>Kind of an injury reported in the onboarding health screen.</summary>
public enum ReportedInjuryKind { Muscle, Tendon, Ligament, Bone, Other }

/// <summary>Body side of a reported injury.</summary>
public enum BodySide { Left, Right, Central }

/// <summary>
/// A magic link (brief §4.5: per-athlete invite link + QR; in the demo the links work locally without email).
/// Only the SHA-256 hash of the token is stored, so a database copy can't be used to open someone's onboarding.
/// Creating a new link for the same person revokes the old one.
/// </summary>
public class OnboardingInvite
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    /// <summary>Set for guardian links.</summary>
    public int? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }
    public InviteKind Kind { get; set; }
    /// <summary>Lower-case hex SHA-256 of the token.</summary>
    public required string TokenHash { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime? RevokedUtc { get; set; }
}

/// <summary>
/// An under-18 athlete asking to switch a consent on. It has no effect until a parent or guardian confirms it with
/// their own link, which writes a guardian consent record (POPIA ss34–35: prior consent of a competent person).
/// A minor switching a consent off needs no confirmation: that takes effect at once.
/// </summary>
public class ConsentRequest
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public ConsentType ConsentType { get; set; }
    /// <summary>Privacy notice version the athlete saw.</summary>
    public required string Version { get; set; }
    public DateTime RequestedUtc { get; set; }
    /// <summary>When the guardian answered (null while pending).</summary>
    public DateTime? ResolvedUtc { get; set; }
    /// <summary>The guardian's answer (null while pending).</summary>
    public bool? Approved { get; set; }
}

/// <summary>
/// The onboarding health screen (brief §4.5 step 4): yes/no questions and earlier injuries from the body map. Health is
/// special personal information (POPIA s26): only medical staff and the athlete see it, and only with health consent.
/// </summary>
public class HealthScreen
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public DateTime CompletedUtc { get; set; }

    /// <summary>
    /// A "yes" to a heart question: the medical team must review it, and maximal tests wait until a doctor clears the
    /// athlete (AHA 14-element screen, Maron et al. 2014). Stays open until cleared, whatever later screens say.
    /// </summary>
    public bool MedicalReviewNeeded { get; set; }

    /// <summary>When the medical team recorded the doctor's clearance (null while the review is open).</summary>
    public DateTime? MedicalClearedUtc { get; set; }

    public List<HealthScreenAnswer> Answers { get; set; } = [];
    public List<ReportedInjury> PreviousInjuries { get; set; } = [];
}

/// <summary>One yes/no answer.</summary>
public class HealthScreenAnswer
{
    public int Id { get; set; }
    public int HealthScreenId { get; set; }
    /// <summary>Stable question key, e.g. "current-pain".</summary>
    public required string QuestionKey { get; set; }
    public bool Answer { get; set; }
}

/// <summary>An earlier injury the athlete reported on the body map.</summary>
public class ReportedInjury
{
    public int Id { get; set; }
    public int HealthScreenId { get; set; }
    /// <summary>Body-map region key, e.g. "hamstring".</summary>
    public required string BodyRegion { get; set; }
    public BodySide Side { get; set; }
    public int Year { get; set; }
    public ReportedInjuryKind Kind { get; set; }
}
