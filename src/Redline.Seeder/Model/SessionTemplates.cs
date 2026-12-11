using Redline.Domain;

namespace Redline.Seeder.Model;

/// <summary>
/// A training session type. External load is a share of the athlete's own per-90 match demand.
/// </summary>
/// <param name="Key">Stable key, also used by the What-If planner.</param>
/// <param name="Title">Display title.</param>
/// <param name="Type">Session type.</param>
/// <param name="Code">Microcycle day.</param>
/// <param name="DurationMin">Planned duration.</param>
/// <param name="RpeMean">Typical CR-10 rating.</param>
/// <param name="TotalDistanceShare">Share of the athlete's per-90 match total distance.</param>
/// <param name="HsrShare">Share of per-90 match HSR distance.</param>
/// <param name="SprintShare">Share of per-90 match sprint distance.</param>
/// <param name="AccelShare">Share of per-90 match accel/decel counts.</param>
/// <param name="MaxSpeedShareOfMss">Typical session peak speed as a share of the athlete's maximal sprint speed.</param>
internal sealed record SessionTemplate(
    string Key,
    string Title,
    SessionType Type,
    MatchDayCode? Code,
    int DurationMin,
    double RpeMean,
    double TotalDistanceShare,
    double HsrShare,
    double SprintShare,
    double AccelShare,
    double MaxSpeedShareOfMss);

/// <summary>
/// ASSUMPTION — MOSTLY UNSOURCED (brief §7.3, review note "unsourced and needs tuning").
/// The distance shares by match-day code come from the brief, except MD-2 (0.50 → 0.38) and MD+1 recovery
/// (0.30 → 0.22), lowered after the Phase 1 review so intensity matches Coutinho et al. 2024
/// (Biol Sport 41(4):155–164: MD-2 ≈ 49–65 m/min; MD-3 ≈ 104 m/min in a 1st-division team).
/// Durations, RPEs, accel shares and peak-speed shares are our own estimates. The sanity report prints the m/min.
/// </summary>
internal static class SessionTemplates
{
    public static readonly SessionTemplate MdMinus4 =
        new("md-4-strength-ssg", "MD-4 Strength / small-sided", SessionType.Training, MatchDayCode.MDMinus4, 85, 6, 0.65, 0.40, 0.30, 0.80, 0.82);

    public static readonly SessionTemplate MdMinus3 =
        new("md-3-high-intensity", "MD-3 High-intensity", SessionType.Training, MatchDayCode.MDMinus3, 80, 7, 0.75, 0.70, 0.60, 0.60, 0.93);

    public static readonly SessionTemplate MdMinus2 =
        new("md-2-tactical", "MD-2 Tactical", SessionType.Training, MatchDayCode.MDMinus2, 65, 4, 0.38, 0.30, 0.20, 0.35, 0.80);

    public static readonly SessionTemplate MdMinus1 =
        new("md-1-activation", "MD-1 Activation", SessionType.Training, MatchDayCode.MDMinus1, 50, 3, 0.35, 0.15, 0.15, 0.25, 0.85);

    /// <summary>MD+1 for players with ≥ 45 match minutes.</summary>
    public static readonly SessionTemplate Recovery =
        new("md+1-recovery", "MD+1 Recovery", SessionType.Recovery, MatchDayCode.MDPlus1, 50, 2, 0.22, 0.05, 0.00, 0.10, 0.62);

    /// <summary>MD+1 "top-up" for unused subs, low-minute subs and players not in the matchday squad.</summary>
    public static readonly SessionTemplate TopUp =
        new("md+1-top-up", "MD+1 Top-up", SessionType.Training, MatchDayCode.MDPlus1, 50, 6, 0.40, 0.50, 0.45, 0.50, 0.90);

    /// <summary>Match: load scales with minutes played; RPE mean for a full match.</summary>
    public static readonly SessionTemplate Match =
        new("match", "Match", SessionType.Match, MatchDayCode.MD, 94, 8, 1.0, 1.0, 1.0, 1.0, 1.0);

    public static readonly SessionTemplate Off =
        new("off", "Off", SessionType.Recovery, MatchDayCode.MDPlus2, 0, 0, 0, 0, 0, 0, 0);

    public static SessionTemplate ForTrainingDay(MatchDayCode code) => code switch
    {
        MatchDayCode.MDMinus4 => MdMinus4,
        MatchDayCode.MDMinus3 => MdMinus3,
        MatchDayCode.MDMinus2 => MdMinus2,
        MatchDayCode.MDMinus1 => MdMinus1,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Not a team training day."),
    };

    public static IReadOnlyList<SessionTemplate> All => [MdMinus4, MdMinus3, MdMinus2, MdMinus1, Recovery, TopUp, Match];
}
