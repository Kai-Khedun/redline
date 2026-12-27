namespace Redline.Domain;

// All enums are stored as their names (strings) in PostgreSQL so the tables read clearly in a SQL client.

public enum Sport { Football, RugbyUnion }

/// <summary>Position group. Drives the positional GPS profiles (brief §7.3).</summary>
public enum Position
{
    /// <summary>Goalkeeper.</summary>
    GK,
    /// <summary>Centre-back.</summary>
    CB,
    /// <summary>Full-back (RB/LB).</summary>
    FB,
    /// <summary>Central midfielder.</summary>
    CM,
    /// <summary>Winger / wide midfielder.</summary>
    W,
    /// <summary>Forward / striker.</summary>
    FW,
}

public enum DominantFoot { Left, Right, Both }

/// <summary>Availability shown to staff. Not a medical diagnosis.</summary>
public enum AvailabilityStatus
{
    /// <summary>Training and selectable.</summary>
    Available,
    /// <summary>Training with modifications (for example a return-to-play stage).</summary>
    Modified,
    /// <summary>Not training with the squad (injured, ill, away).</summary>
    Unavailable,
}

/// <summary>The five granular consent toggles from onboarding (brief §4.5, POPIA s18).</summary>
public enum ConsentType
{
    /// <summary>(a) GPS and performance data, including session RPE and jump tests.</summary>
    GpsPerformance,
    /// <summary>(b) Health and medical information (injuries, medical notes). POPIA s26 special personal information.</summary>
    HealthMedical,
    /// <summary>(c) HRV, resting heart rate and daily wellness answers. POPIA s26 special personal information.</summary>
    HrvWellness,
    /// <summary>(d) Sharing with external parties (national team, agents).</summary>
    ExternalSharing,
    /// <summary>(e) Research use of de-identified data.</summary>
    Research,
}

public enum ConsentGivenBy
{
    /// <summary>The athlete (adults only).</summary>
    Self,
    /// <summary>A parent or guardian, the POPIA "competent person" for an athlete under 18 (ss34–35).</summary>
    Guardian,
}

public enum OnboardingStep
{
    Welcome,
    Consent,
    GuardianConsent,
    Profile,
    HealthScreen,
    BaselineTests,
    DevicePairing,
    CheckinSetup,
    CardMint,
}

public enum OnboardingState
{
    NotStarted,
    InProgress,
    WaitingForGuardian,
    Complete,
    /// <summary>The step does not apply (for example guardian consent for an adult).</summary>
    NotRequired,
}

public enum DeviceType
{
    GpsVest,
    HeartRateStrap,
    HrvSensor,
    /// <summary>Sends its position to Redline while the player is moving, with a key of its own.</summary>
    LiveTracker,
}

public enum BaselineTestType
{
    /// <summary>Countermovement jump height (cm).</summary>
    Cmj,
    /// <summary>10 m sprint time (s).</summary>
    Sprint10,
    /// <summary>30 m sprint time (s).</summary>
    Sprint30,
    /// <summary>Maximal sprint speed (m/s).</summary>
    MaxSpeed,
    /// <summary>30-15 Intermittent Fitness Test final velocity V_IFT (km/h).</summary>
    Ift3015,
    /// <summary>Yo-Yo Intermittent Recovery level 1 distance (m).</summary>
    YoYoIr1,
    /// <summary>Resting heart rate (bpm).</summary>
    RestingHr,
    /// <summary>Morning RMSSD (ms), seated, 1–5 min, on waking.</summary>
    MorningHrv,
}

public enum BaselineTestState
{
    Completed,
    /// <summary>Booked but not done yet: the value is null.</summary>
    Scheduled,
}

public enum SessionType
{
    Training,
    Match,
    Recovery,
    /// <summary>Individual rehabilitation session for an injured athlete.</summary>
    Rehab,
}

/// <summary>Microcycle day relative to the nearest match (MD = match day).</summary>
public enum MatchDayCode
{
    MDMinus4,
    MDMinus3,
    MDMinus2,
    MDMinus1,
    MD,
    MDPlus1,
    MDPlus2,
}

/// <summary>GPS session data quality, used by the Data Trust panel.</summary>
public enum DataQuality
{
    Good,
    /// <summary>Short signal gaps; totals are usable but slightly uncertain.</summary>
    Fair,
    /// <summary>Major dropout; totals are unreliable.</summary>
    Poor,
}

/// <summary>
/// Time-loss severity, using the football injury consensus categories
/// (Fuller et al. 2006, Br J Sports Med 40:193–201): slight 0 days, minimal 1–3, mild 4–7, moderate 8–28, severe &gt; 28 days.
/// </summary>
public enum InjurySeverity { Slight, Minimal, Mild, Moderate, Severe }

/// <summary>
/// Return-to-play stages: the return-to-sport continuum (Ardern et al. 2016) with the
/// "control → chaos" running progression (Taberner et al. 2019) as the rehab content.
/// </summary>
public enum RtpStage
{
    Injured,
    RehabControl,
    ReturnToParticipation,
    ReturnToSport,
    ReturnToPerformance,
}

public enum RtpMetric
{
    /// <summary>Peak speed in the last 14 days as % of the athlete's baseline maximal sprint speed.</summary>
    MaxSpeedPctOfBaselineMss,
    /// <summary>Latest CMJ height as % of the athlete's pre-injury CMJ baseline.</summary>
    CmjPctOfBaseline,
    /// <summary>Current chronic load as % of the athlete's pre-injury chronic load.</summary>
    ChronicLoadPctOfPreInjury,
    /// <summary>High-speed running exposure as % of the athlete's own pre-injury match demand.</summary>
    HsrPctOfMatchDemand,
}

public enum CriterionOperator { GreaterOrEqual, LessOrEqual }

public enum TrackingSource { SkillCorner, Metrica }

/// <summary>Wellness questionnaire scale. Redline uses McLean-style 1–5 where higher = better.</summary>
public enum WellnessScale
{
    /// <summary>McLean et al. 2010 style: 5 items, 1–5, higher = better.</summary>
    McLean1To5HigherIsBetter,
}
