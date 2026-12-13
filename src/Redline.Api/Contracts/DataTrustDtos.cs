namespace Redline.Api.Contracts;

/// <summary>The Data Trust panel (brief §4.8): how far each athlete's numbers can be trusted, and the squad score.</summary>
/// <param name="SquadScore">Mean of the athletes' trust scores (0–100), or null when nothing applies.</param>
/// <param name="LowCutoffPct">A share below this is "low" (the same cut-off that greys out load ratios).</param>
/// <param name="ScoreFormula">How the score is worked out, in words.</param>
public sealed record DataTrustDto(DateOnly From, DateOnly To, int WindowDays, double? SquadScore, double LowCutoffPct, string ScoreFormula,
    IReadOnlyList<AthleteTrustDto> Athletes);

/// <summary>One athlete's data quality.</summary>
/// <param name="Score">Mean of the shares that apply (0–100), or null.</param>
/// <param name="HistoryDays">Days of load history (since the first session).</param>
/// <param name="Suppressed">Metrics not shown today, and why.</param>
/// <param name="GpsIssues">Team sessions in the window without a clean GPS record (most recent first).</param>
public sealed record AthleteTrustDto(int AthleteId, string Name, int ShirtNumber, string PositionLabel, double? Score,
    TrustShareDto CheckIns, TrustShareDto Rpe, TrustShareDto Gps, int HistoryDays, IReadOnlyList<SuppressedMetricDto> Suppressed,
    IReadOnlyList<GpsIssueDto> GpsIssues);

/// <summary>One share: done of expected.</summary>
/// <param name="State">Available, NotConsented (consent off), or NothingExpected.</param>
public sealed record TrustShareDto(string State, double? Pct, int Done, int Expected, bool Low);

/// <summary>A metric that isn't shown today.</summary>
/// <param name="State">BuildingBaseline, NoRecentData, NotConsented, LowCompliance or InsufficientData.</param>
/// <param name="Detail">E.g. "9 of 14 entries".</param>
public sealed record SuppressedMetricDto(string Metric, string State, string Detail);

/// <summary>A team session without a clean GPS record.</summary>
/// <param name="Quality">Fair (short gaps), Poor (major dropout) or Missing (no record).</param>
public sealed record GpsIssueDto(DateOnly Date, string Title, string Quality);
