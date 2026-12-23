namespace Redline.Api.Contracts;

/// <summary>What the planner page needs before the first projection.</summary>
/// <param name="Today">The demo's today; the plan covers the next 7 days.</param>
/// <param name="Days">The 7 planned days with the squad's default plan.</param>
/// <param name="Templates">Session templates, heaviest first (staff can edit duration and RPE in the planner).</param>
/// <param name="Athletes">Who can be planned for.</param>
/// <param name="Bands">The thresholds the projection uses (from the squad's config).</param>
/// <param name="SuggestionRule">The deterministic rule behind "Apply suggestion", shown in the UI.</param>
/// <param name="DefaultOverrides">Each player's expected match-day role from the last match (see <paramref name="DefaultsRule"/>).</param>
/// <param name="DefaultsRule">How the per-player defaults were chosen, shown in the UI.</param>
public sealed record PlannerSetupDto(
    DateOnly Today,
    IReadOnlyList<PlannerDayDto> Days,
    IReadOnlyList<PlannerTemplateDto> Templates,
    IReadOnlyList<PlannerAthleteDto> Athletes,
    PlannerBandsDto Bands,
    string SuggestionRule,
    IReadOnlyList<PlannerOverrideDto> DefaultOverrides,
    string DefaultsRule);

/// <summary>A planned day and its default template from the club's plan.</summary>
public sealed record PlannerDayDto(DateOnly Date, string DefaultTemplateKey);

/// <summary>A session template.</summary>
/// <param name="ExpectedLoadAu">RPE × duration.</param>
/// <param name="HsrSharePct">Expected HSR as a % of the player's own match HSR (per 90 min).</param>
/// <param name="Effort">How hard it is meant to be, in words ("easy", "hard").</param>
/// <param name="Source">Where duration and RPE come from (a club template, or this season's match appearances).</param>
public sealed record PlannerTemplateDto(string Key, string Title, string MatchDayCode, int DurationMin, int Rpe, int ExpectedLoadAu, double HsrSharePct, bool IsMatch, string Effort, string Source);

/// <summary>An athlete in the planner.</summary>
/// <param name="Availability">Available / Modified / Unavailable (unavailable players are planned by the medical team).</param>
public sealed record PlannerAthleteDto(int AthleteId, string Name, int ShirtNumber, string Position, string Availability);

/// <summary>Bands and thresholds used to highlight projections.</summary>
public sealed record PlannerBandsDto(double TypicalLow, double TypicalHigh, double ReviewThreshold, double WeekChangeReviewPct, double MonotonyCutOff, int MinChronicHistoryDays);

/// <summary>A plan to project: the squad's plan, per-athlete changes, and any template values staff edited.</summary>
/// <param name="Templates">Edited template values; suggestions use these, so "Apply" gives exactly what the text says.</param>
public sealed record PlannerRequestDto(IReadOnlyList<PlannedSessionDto> SquadPlan, IReadOnlyList<PlannerOverrideDto>? Overrides, IReadOnlyList<TemplateEditDto>? Templates = null);

/// <summary>A template's edited duration and RPE.</summary>
public sealed record TemplateEditDto(string Key, int DurationMin, int Rpe);

/// <summary>One planned session (a 0-minute session is a day off).</summary>
public sealed record PlannedSessionDto(DateOnly Date, string TemplateKey, int DurationMin, int Rpe);

/// <summary>A per-athlete change to the squad plan on one day.</summary>
public sealed record PlannerOverrideDto(int AthleteId, DateOnly Date, string TemplateKey, int DurationMin, int Rpe);

/// <summary>Projections for every athlete, worst first.</summary>
public sealed record PlannerResponseDto(IReadOnlyList<AthleteProjectionDto> Athletes);

/// <summary>One athlete's projection.</summary>
/// <param name="Availability">Available, Modified, Unavailable (not projected), NotAvailable / NotConsented (no load data shared).</param>
/// <param name="TodayAcwrEwma">Acute vs chronic (EWMA) today.</param>
/// <param name="PeakAcwrEwma">Highest EWMA ratio over the planned days.</param>
/// <param name="EndAcwrEwma">EWMA ratio on the last planned day.</param>
/// <param name="EndAcwrUncoupled">Uncoupled rolling ratio on the last planned day (no band).</param>
/// <param name="PlannedLoadAu">Expected load of the plan.</param>
/// <param name="EndMonotony">Monotony over the last 7 planned days, or null.</param>
/// <param name="EndStrainAu">Strain over the last 7 planned days, or null.</param>
/// <param name="FlaggedDays">Planned days with any load-context flag (week-on-week change and monotony included).</param>
/// <param name="AboveTypicalDays">Planned days with acute vs chronic (EWMA) above the typical range: the planner's highlight.</param>
/// <param name="RapidIncreaseDays">Planned days above the review marker.</param>
/// <param name="BelowTypicalDays">Planned days below the typical range (shown as a note, not highlighted).</param>
/// <param name="NoteDays">Planned days with a week-on-week change or monotony note.</param>
/// <param name="ChronicUnlocksInDays">Days still needed for chronic load at the end of the plan (0 = unlocked); null when not projected.</param>
/// <param name="HsrPer90M">The player's own HSR per 90 match minutes (else their position group's), or null without match data.</param>
/// <param name="PlannedHsrM">Expected HSR over the plan: Σ template share (scaled by planned ÷ default minutes) × <paramref name="HsrPer90M"/>.</param>
/// <param name="NoSuggestion">Why there is no suggestion for a highlighted player, worked out from the plan.</param>
/// <param name="Flags">Every flag on a planned day.</param>
/// <param name="Days">The last 21 days and the 7 planned days.</param>
/// <param name="Suggestion">A lighter swap that removes flagged days, if one exists.</param>
public sealed record AthleteProjectionDto(
    int AthleteId,
    string Name,
    int ShirtNumber,
    string Availability,
    double? TodayAcwrEwma,
    double? PeakAcwrEwma,
    double? EndAcwrEwma,
    double? EndAcwrUncoupled,
    double PlannedLoadAu,
    double? EndMonotony,
    double? EndStrainAu,
    int FlaggedDays,
    int AboveTypicalDays,
    int RapidIncreaseDays,
    int BelowTypicalDays,
    int NoteDays,
    int? ChronicUnlocksInDays,
    double? HsrPer90M,
    double? PlannedHsrM,
    IReadOnlyList<ProjectedFlagDto> Flags,
    IReadOnlyList<ProjectedDayDto> Days,
    PlanSuggestionDto? Suggestion,
    string? NoSuggestion);

/// <summary>A load-context flag on a planned day.</summary>
public sealed record ProjectedFlagDto(DateOnly Date, string Kind, double Value, double Threshold, string Text);

/// <summary>One day of history or plan.</summary>
public sealed record ProjectedDayDto(DateOnly Date, bool IsPlanned, string? TemplateKey, double LoadAu, double? AcuteEwmaAu, double? ChronicEwmaAu, double? AcwrEwma, string? Band, double? AcwrUncoupled);

/// <summary>"Apply suggestion": the swap, its numbers and the rule.</summary>
public sealed record PlanSuggestionDto(
    DateOnly Date,
    string FromTemplateKey,
    string ToTemplateKey,
    int FromLoadAu,
    int ToLoadAu,
    int RapidIncreaseDaysBefore,
    int RapidIncreaseDaysAfter,
    int AboveTypicalDaysBefore,
    int AboveTypicalDaysAfter,
    int FlaggedDaysBefore,
    int FlaggedDaysAfter,
    double? PeakAcwrBefore,
    double? PeakAcwrAfter,
    string Text);
