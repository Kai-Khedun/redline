namespace Redline.Api.Contracts;

/// <summary>The return-to-play board (brief §4.7): the five stages and every open (or recently closed) case.</summary>
/// <param name="CanMove">The caller may move cases and edit criteria (medical staff).</param>
/// <param name="SignOffAs">The sign-off this caller gives: "Physio", "Performance", or null.</param>
/// <param name="CriteriaNote">Shown with every criteria list: they are staff-set, and context for a human decision.</param>
public sealed record RtpBoardDto(DateOnly Today, IReadOnlyList<RtpStageDto> Stages, IReadOnlyList<RtpCardDto> Cases, bool CanMove, string? SignOffAs, string CriteriaNote);

/// <summary>A column of the board (Ardern et al. 2016 return-to-sport continuum; Taberner et al. 2019 control → chaos).</summary>
/// <param name="PlainTitle">The step in plain words, e.g. "Full training".</param>
public sealed record RtpStageDto(string Key, string Title, string Description, string PlainTitle);

/// <summary>One case on the board.</summary>
/// <param name="DataAvailability">Whether the card's medical detail can be shown: Available, or NotConsented (health &amp; medical consent off).</param>
/// <param name="Criteria">Staff-set criteria with live values (empty without health consent).</param>
/// <param name="ChronicCurve">Chronic load (EWMA, AU/day) from 2 weeks before the injury to today: the rebuilding curve.</param>
/// <param name="PreInjuryChronicAu">Chronic load on the day before the injury (the curve's reference line).</param>
/// <param name="Closed">Returned to performance: kept on the board for a while, no longer movable.</param>
public sealed record RtpCardDto(
    int CaseId,
    int AthleteId,
    string Name,
    int ShirtNumber,
    string PositionLabel,
    string DataAvailability,
    RtpInjuryDto? Injury,
    string Stage,
    DateOnly StageEnteredOn,
    int DaysInStage,
    IReadOnlyList<RtpCriterionLiveDto> Criteria,
    RtpSignOffDto SignOff,
    IReadOnlyList<ChronicPointDto> ChronicCurve,
    double? PreInjuryChronicAu,
    bool Closed);

/// <summary>The injury behind a case. Clinical notes for medical staff only.</summary>
public sealed record RtpInjuryDto(string BodyRegion, string Type, string Severity, DateOnly DateOfInjury, int DaysSinceInjury, DateOnly? ExpectedReturn,
    DateOnly? ReturnedOn, string? Notes);

/// <summary>A staff-set criterion with its live value.</summary>
/// <param name="Label">E.g. "Max speed ≥ 90% of baseline MSS".</param>
/// <param name="ValuePct">Live value as % of the athlete's own reference, or null (see <paramref name="Missing"/>).</param>
/// <param name="Current">The athlete's current value in <paramref name="Unit"/>.</param>
/// <param name="Reference">The pre-injury reference in <paramref name="Unit"/>.</param>
/// <param name="Met">Whether the target is met, or null when there's no value yet.</param>
/// <param name="Formula">How the value is worked out (for the "how is this calculated?" drawer).</param>
/// <param name="Basis">Set when the reference is a fallback (e.g. no full match before the injury), shown under the value.</param>
/// <param name="PlainLabel">What is measured, in plain words, e.g. "Top speed".</param>
public sealed record RtpCriterionLiveDto(int Id, string Metric, string Label, string Operator, double TargetPct, double? ValuePct, double? Current,
    double? Reference, string Unit, DateOnly? CurrentOn, bool? Met, string? Missing, string Formula, string? Basis, string PlainLabel);

/// <summary>The shared sign-off for "return to performance": physio and head of performance, each with their reason.</summary>
/// <param name="PhysioPlayerView">How the player told the physio they feel about returning (Ready or NotSure; null before that sign-off).</param>
/// <param name="PerformancePlayerView">How the player told the head of performance they feel.</param>
public sealed record RtpSignOffDto(string? PhysioBy, DateTime? PhysioUtc, string? PerformanceBy, DateTime? PerformanceUtc,
    string? PhysioNote, string? PerformanceNote, string? PhysioPlayerView, string? PerformancePlayerView);

/// <summary>
/// A sign-off: the player's view (asked first: Ready, NotSure or NotReady; NotReady stops the sign-off) and the reason,
/// required when a criterion is unmet or the player isn't sure.
/// </summary>
public sealed record RtpSignOffRequestDto(string? PlayerView, string? Note);

/// <summary>Chronic load on one day.</summary>
public sealed record ChronicPointDto(DateOnly Date, double ChronicAu);

/// <summary>Move a case to another stage (not to "return to performance": that needs both sign-offs).</summary>
public sealed record RtpStageChangeDto(string Stage);

/// <summary>Change a criterion's target (% of the athlete's own reference).</summary>
public sealed record RtpTargetDto(double TargetPct);
