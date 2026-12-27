namespace Redline.Api.Contracts;

// Response shapes. Enum-like values are strings so the generated TypeScript stays readable.
// Every number that may be undefined is nullable, with an availability string saying why ("BuildingBaseline", …).

/// <summary>Public facts about the demo (club, dates, credits, hosting notice). No athlete data: the squad list needs sign-in.</summary>
public sealed record MetaDto(
    string ClubName,
    string SquadName,
    string Season,
    DateOnly AsOf,
    DateOnly FirstDate,
    bool IsSynthetic,
    string GeneratorVersion,
    IReadOnlyList<string> Credits,
    string HostingNotice);

public sealed record RoleDto(string Key, string Label, string Sees);

public sealed record AthleteOptionDto(int Id, string Name, int ShirtNumber);

public sealed record MetricInfoDto(string Key, string Name, string Formula, string Citation, string WhatItDoesNotMean);

// ---------------------------------------------------------------- Squad overview

public sealed record SquadOverviewDto(
    DateOnly AsOf,
    KpiDto Kpis,
    IReadOnlyList<ConstellationPlayerDto> Players,
    TodaysBriefDto Brief,
    IReadOnlyList<MicrocycleDayDto> Microcycle);

public sealed record KpiDto(
    int AvailableCount,
    int SquadSize,
    double AvailabilityPct,
    int FlaggedCount,
    int CautionCount,
    double? SquadAcuteAu,
    double? SquadChronicAu,
    double? SquadAcwrEwma,
    int? CheckInsToday,
    int? CheckInsExpected,
    double? CheckInCompliancePct,
    int? DaysToNextMatch,
    string SquadTrainingPlain);

/// <param name="DisplayStatus">What the orb shows: Ready / Caution / Flag / InsufficientData, or Unavailable (availability outranks readiness).</param>
/// <param name="ReadinessStatus">The engine's readiness status, or NotAssessed for an unavailable player (never "Ready" for an injured player).</param>
/// <param name="Availability">Available / Modified / Unavailable.</param>
/// <param name="AcuteRing">Acute load relative to the squad's highest (0–1), for the orb's ring thickness.</param>
public sealed record ConstellationPlayerDto(
    int Id,
    string FirstName,
    string LastName,
    int ShirtNumber,
    string PositionGroup,
    string PositionLabel,
    string DisplayStatus,
    string ReadinessStatus,
    string Availability,
    decimal? ReadinessIndex,
    double AcuteRing,
    IReadOnlyList<string> LoadFlags,
    bool IsMinor);

public sealed record TodaysBriefDto(string Headline, IReadOnlyList<BriefItemDto> Items);

/// <param name="Section">"needs-a-look", "keep-an-eye-on" or "availability".</param>
/// <param name="Text">The finding in sport-science words, with its numbers.</param>
/// <param name="Plain">The same finding as short everyday sentences.</param>
/// <param name="Line">For "needs-a-look": the line that shows why, or null when the caller's role may not see it.</param>
public sealed record BriefItemDto(int AthleteId, string Name, string Section, string Severity, string Text, IReadOnlyList<string> Plain, UsualLineDto? Line = null);

/// <summary>"Your line": every area of a player against their own usual range.</summary>
/// <param name="First">Key of the line to open with (the one that most needs a look), or null when none can be drawn yet.</param>
public sealed record UsualLinesDto(DateOnly AsOf, string? First, IReadOnlyList<UsualLineDto> Lines);

/// <param name="Key">"mornings", "heart", "jump" or "training".</param>
/// <param name="Level">Red / Amber / Load / Context / Green / Unavailable: the same as the status uses.</param>
/// <param name="Text">One plain sentence.</param>
/// <param name="Reason">The same in sport-science words.</param>
/// <param name="Numbers">False when the caller's role gets the sentence only. Then there are no points and no counts.</param>
/// <param name="Have">History so far, for "9 of 14 days".</param>
/// <param name="Need">History needed before there is a usual range.</param>
/// <param name="Unit">Unit of the points.</param>
/// <param name="Points">Oldest first: a day each, or a test each for jumps.</param>
public sealed record UsualLineDto(string Key, string Level, string Availability, string Text, string Reason, bool Numbers, int Have, int Need, string Unit, IReadOnlyList<UsualPointDto> Points);

/// <param name="Value">Null when nothing was measured.</param>
/// <param name="Low">Lower edge of the player's usual range that day; null while it is still being learned.</param>
/// <param name="Side">Below / Inside / Above, or null when it can't be said.</param>
public sealed record UsualPointDto(DateOnly Date, double? Value, double? Low, double? High, string? Side);

/// <param name="Kind">"actual" (squad mean sRPE of the session) or "planned" (template expectation).</param>
/// <param name="Effort">Planned days: how hard the session is meant to be, in words ("easy", "hard"); null for past days.</param>
public sealed record MicrocycleDayDto(DateOnly Date, string Code, string Label, string Kind, double? LoadAu, bool IsToday, string? Effort);

// ---------------------------------------------------------------- Player 360

public sealed record AthleteCardDto(
    int Id,
    string FirstName,
    string LastName,
    int ShirtNumber,
    string PositionGroup,
    string PositionLabel,
    int Age,
    bool IsMinor,
    string Availability,
    DateOnly JoinedOn,
    int DaysOfHistory);

/// <param name="Tabs">Which tabs the caller may open (the API also enforces this per endpoint).</param>
/// <param name="Index">Readiness Index waterfall: only for roles with health detail, and never while unavailable.</param>
/// <param name="AvailabilityNote">Plain words for a non-available athlete ("full training, not yet match-fit …"); null when available.</param>
public sealed record AthleteSummaryDto(
    DateOnly AsOf,
    AthleteCardDto Athlete,
    string ReadinessStatus,
    string DisplayStatus,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<DomainSignalDto> Domains,
    IReadOnlyList<LoadFlagDto> LoadFlags,
    ReadinessIndexDto? Index,
    TabAccessDto Tabs,
    string? AvailabilityNote,
    string PlainVerdict);

public sealed record TabAccessDto(bool Load, bool Wellness, bool Neuromuscular, bool Medical, bool Growth);

/// <param name="Level">Green / Amber / Red / Unavailable / Context.</param>
/// <param name="Deviation">Signed deviation (negative = worse); null for roles that only see the composite status.</param>
public sealed record DomainSignalDto(string Domain, string Availability, string Level, double? Deviation, string Unit, string Reason, string Plain);

public sealed record LoadFlagDto(string Kind, double Value, double Threshold, string Text, string Plain);

public sealed record ReadinessIndexDto(decimal Start, IReadOnlyList<WaterfallStepDto> Steps, decimal Index, string Label);

public sealed record WaterfallStepDto(string Key, string Label, double Weight, double DeviationUsed, string Unit, decimal Penalty, string Evidence, string MetricKey);

// ---------------------------------------------------------------- Load tab

public sealed record LoadViewDto(
    DateOnly From,
    DateOnly To,
    string Availability,
    IReadOnlyList<DailyLoadDto> Days,
    AcwrDto Ewma,
    AcwrDto Uncoupled,
    WeekChangeDto WeekChange,
    IReadOnlyList<WeekDto> Weeks,
    double RpeCompliancePct,
    bool IsLowCompliance,
    IReadOnlyList<LoadFlagDto> Flags,
    IReadOnlyList<GpsSessionDto> GpsSessions,
    double? MaxSprintSpeedMs);

public sealed record DailyLoadDto(DateOnly Date, double LoadAu, int ImputedSessions, double? AcuteEwmaAu, double? ChronicEwmaAu, double? AcwrEwma, double? AcwrUncoupled);

/// <param name="Band">EWMA only: BelowTypical / Typical / AboveTypical / RapidIncrease. Null for the uncoupled view (no band).</param>
/// <param name="TypicalLow">EWMA only: lower edge of the neutral typical range (config). Null for the uncoupled view.</param>
/// <param name="TypicalHigh">EWMA only: upper edge of the typical range (config).</param>
/// <param name="ReviewThreshold">EWMA only: "rapid increase — review" marker (config).</param>
public sealed record AcwrDto(
    string Method,
    string Availability,
    double? AcuteAu,
    double? ChronicAu,
    double? Ratio,
    string? Band,
    int HistoryDays,
    int DaysNeeded,
    int UnlocksInDays,
    double? TypicalLow,
    double? TypicalHigh,
    double? ReviewThreshold,
    int AcuteWindowDays,
    int ChronicWindowDays,
    double MonotonyCutOff);

public sealed record WeekChangeDto(string Availability, double ThisWeekAu, double? PreviousWeekAu, double? ChangePct);

public sealed record WeekDto(DateOnly WeekEnding, double LoadAu, string MonotonyAvailability, double? Monotony, double? StrainAu);

/// <param name="FromVestFile">Worked out by Redline from an imported vest file, not reported by the vest system itself.</param>
public sealed record GpsSessionDto(
    DateOnly Date,
    string Title,
    int DurationMin,
    double TotalDistanceM,
    double HsrDistanceM,
    double SprintDistanceM,
    int Accels,
    int Decels,
    double MaxSpeedMs,
    double MaxSpeedKmh,
    double? PctOfMss,
    double SampleRateHz,
    string DataQuality,
    bool FromVestFile);

// ---------------------------------------------------------------- Wellness / HRV tabs

public sealed record WellnessViewDto(DateOnly From, DateOnly To, string Availability, int BaselineEntries, int EntriesNeeded, IReadOnlyList<WellnessDayDto> Days);

/// <param name="Items">Per item: raw answer and z-score (null when not computable that day).</param>
public sealed record WellnessDayDto(DateOnly Date, string Availability, double? WellnessZ, IReadOnlyList<WellnessItemDto> Items);

public sealed record WellnessItemDto(string Item, int? Raw, double? Z);

public sealed record HrvViewDto(DateOnly From, DateOnly To, string Availability, bool IsProvisional, IReadOnlyList<HrvDayDto> Days, double? RestingHr7, double? RestingHr60);

public sealed record HrvDayDto(DateOnly Date, double? LnRmssd, int? RestingHr, double? Rolling7, double? BandLower, double? BandUpper, string? Position);

// ---------------------------------------------------------------- Neuromuscular tab

public sealed record CmjViewDto(string Availability, int BaselineTests, int TestsNeeded, IReadOnlyList<CmjPointDto> Tests);

public sealed record CmjPointDto(
    DateOnly Date,
    double HeightCm,
    double? RsiMod,
    double? BaselineCm,
    double? SwcCm,
    double? TypicalErrorCm,
    double? ChangePct,
    double? DeviationSd,
    bool IsWithinNoise,
    string Wording);

// ---------------------------------------------------------------- Medical / growth tabs

public sealed record MedicalViewDto(string Availability, IReadOnlyList<InjuryDto> Injuries);

public sealed record InjuryDto(
    int Id,
    DateOnly DateOfInjury,
    string BodyRegion,
    string Type,
    string Severity,
    string Mechanism,
    DateOnly? ExpectedReturn,
    DateOnly? ReturnedOn,
    string? Notes,
    RtpDto? Rtp);

/// <param name="Criteria">Staff-set criteria. The live values are on the return-to-play board.</param>
public sealed record RtpDto(string Stage, DateOnly StageEnteredOn, bool SharedSignOffComplete, IReadOnlyList<RtpCriterionDto> Criteria);

public sealed record RtpCriterionDto(string Metric, string Operator, double Target);

public sealed record GrowthViewDto(string Availability, IReadOnlyList<GrowthMeasurementDto> Measurements, double? VelocityCmPerYear, bool IsRapid, double RapidThresholdCmPerYear, string Note);

public sealed record GrowthMeasurementDto(DateOnly Date, double HeightCm, string? Source);
