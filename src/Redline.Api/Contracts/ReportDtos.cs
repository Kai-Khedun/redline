namespace Redline.Api.Contracts;

/// <summary>
/// The weekly report (brief §4.9): one Monday–Sunday week of availability, readiness flags, load per player, check-in
/// compliance and return-to-play progress, laid out for printing. Coaches get the same report without the health parts.
/// </summary>
/// <param name="WeekStart">Monday.</param>
/// <param name="WeekEnd">Sunday, or today for the current week (then <paramref name="IsPartial"/>).</param>
/// <param name="PreviousWeek">Monday of the week before, if the season has data then.</param>
/// <param name="NextWeek">Monday of the week after, if it has started.</param>
/// <param name="Days">The week's days with the team sessions: planned vs actual (microcycle).</param>
/// <param name="Players">One row per player in the squad that week.</param>
/// <param name="ShowsHealth">False for the Coach: no check-in compliance and no return-to-play section.</param>
/// <param name="Rtp">Return-to-play cases open during the week (null for roles without medical access).</param>
/// <param name="Notes">How to read the report (shown on paper too).</param>
public sealed record WeeklyReportDto(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    bool IsPartial,
    DateOnly? PreviousWeek,
    DateOnly? NextWeek,
    string ClubName,
    string SquadName,
    DateTime GeneratedUtc,
    string GeneratedFor,
    ReportAvailabilityDto Availability,
    IReadOnlyList<ReportDayDto> Days,
    IReadOnlyList<ReportPlayerDto> Players,
    bool ShowsHealth,
    IReadOnlyList<ReportRtpDto>? Rtp,
    IReadOnlyList<string> Notes);

/// <summary>Squad availability for the week.</summary>
/// <param name="Squad">Players in the squad at the end of the week.</param>
/// <param name="AvailableAtEnd">Available at the end of the week (today's status for the current week; no open injury for past weeks).</param>
/// <param name="NewInjuries">Injuries that happened during the week.</param>
/// <param name="Returned">Players who returned to full availability during the week.</param>
/// <param name="Basis">How "available" was decided for this week.</param>
public sealed record ReportAvailabilityDto(int Squad, int AvailableAtEnd, int NewInjuries, int Returned, string Basis);

/// <summary>One day of the microcycle with its team sessions.</summary>
/// <param name="Code">Match-day code of the day's main session ("MD-3"), or "Off".</param>
public sealed record ReportDayDto(DateOnly Date, string Code, IReadOnlyList<ReportSessionDto> Sessions);

/// <summary>
/// A team session: the plan (the session template's RPE × the planned duration) against what the players reported
/// (squad median of session RPE and sRPE load). Coaches' planned and players' perceived intensity often differ
/// (Brink et al. 2014), which is why the two are shown side by side.
/// </summary>
/// <param name="PlannedRpe">The template's intended CR-10 rating (null when the session has no template).</param>
/// <param name="PlannedAu">Planned RPE × planned duration (AU).</param>
/// <param name="MedianRpe">Median reported CR-10 of the players who rated it (consenting players only).</param>
/// <param name="MedianMinutes">Median minutes of the same players (substitutes and modified training pull it down).</param>
/// <param name="MedianAu">Median sRPE load of the same players (AU).</param>
/// <param name="Rated">Players whose rating is counted (null for the Coach: it could reveal who declined consent).</param>
public sealed record ReportSessionDto(string Title, string Type, int PlannedDurationMin, int? PlannedRpe, int? PlannedAu,
    double? MedianRpe, double? MedianMinutes, double? MedianAu, int? Rated);

/// <summary>One player's week.</summary>
/// <param name="AvailabilityNow">Today's availability (Available, Modified, Unavailable) for the current week; null for past weeks.</param>
/// <param name="Statuses">Readiness status per day, Monday first: Ready, Caution, Flag, Insufficient, NotAssessed (unavailable, or an open injury on a past day), or "" (not in the squad yet / after today).</param>
/// <param name="LoadAvailability">Available, NotAvailable (Coach) / NotConsented (others), or NoSessions.</param>
/// <param name="WeekLoadAu">sRPE load this week (AU; missing ratings imputed as on Player 360).</param>
/// <param name="PreviousWeekLoadAu">sRPE load over the same days of the week before (AU): a part week is compared like with like.
/// Null when the player joined during those days (a part-squad week would mislead).</param>
/// <param name="HsrM">High-speed running this week (m), from the team sessions with a GPS record.</param>
/// <param name="HsrSessions">Team sessions with a usable GPS record (Good or Fair quality).</param>
/// <param name="HsrSessionsExpected">Team sessions the player took part in: when larger, HSR is a part count.</param>
/// <param name="AcwrEwma">Acute vs chronic load (EWMA) at the end of the week, or null with <paramref name="AcwrAvailability"/>.</param>
/// <param name="CheckIns">Check-ins done this week (null for the Coach).</param>
/// <param name="CheckInsExpected">Days a check-in was expected (from joining or consenting; null for the Coach).</param>
/// <param name="CheckInState">Available, NotConsented, or null for the Coach.</param>
public sealed record ReportPlayerDto(
    int AthleteId,
    string Name,
    int ShirtNumber,
    string PositionLabel,
    string? AvailabilityNow,
    IReadOnlyList<string> Statuses,
    int Sessions,
    int MatchMinutes,
    string LoadAvailability,
    double? WeekLoadAu,
    double? PreviousWeekLoadAu,
    double? HsrM,
    int? HsrSessions,
    int? HsrSessionsExpected,
    double? AcwrEwma,
    string AcwrAvailability,
    int? CheckIns,
    int? CheckInsExpected,
    string? CheckInState);

/// <summary>A return-to-play case open during the week: its stage now and each criterion at the start and end of the week.</summary>
/// <param name="DataAvailability">Available, or NotConsented (health &amp; medical consent off: no detail).</param>
public sealed record ReportRtpDto(int CaseId, int AthleteId, string Name, string? BodyRegion, string StageNow, int DaysInStage,
    string DataAvailability, IReadOnlyList<ReportRtpCriterionDto> Criteria, bool Closed);

/// <summary>A criterion's % of the player's own reference at the start and the end of the week.</summary>
public sealed record ReportRtpCriterionDto(string Label, double TargetPct, double? StartPct, double? EndPct, bool? MetAtEnd);
