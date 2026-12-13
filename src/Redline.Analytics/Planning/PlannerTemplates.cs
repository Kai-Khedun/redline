namespace Redline.Analytics.Planning;

/// <summary>A session template for the What-If planner (brief §4.4). Expected sRPE load = RPE × duration.</summary>
/// <param name="Key">Stable key (the same keys the seeder uses for the season).</param>
/// <param name="Title">Display title.</param>
/// <param name="MatchDayCode">Usual microcycle day, e.g. "MD-3" (empty for templates used on any day).</param>
/// <param name="DurationMin">Expected duration (min).</param>
/// <param name="Rpe">Expected CR-10 rating.</param>
/// <param name="HsrShareOfMatch">Expected HSR as a share of a full match's HSR (the template's GPS profile).</param>
/// <param name="IsMatch">Matches are never swapped by a suggestion: selection is the coach's call.</param>
public sealed record PlannerTemplate(string Key, string Title, string MatchDayCode, int DurationMin, int Rpe, double HsrShareOfMatch, bool IsMatch)
{
    /// <summary>Expected sRPE load (AU) = RPE × duration; 0 for a day off.</summary>
    public int ExpectedLoadAu => DurationMin > 0 ? Load.SessionRpe.Load(Rpe, DurationMin) : 0;
}

/// <summary>
/// Default templates. Durations, RPEs and HSR shares are the same as the season generator's session templates
/// (a seeder test keeps them in step); they are our own estimates (brief §7.3), not published norms, and staff can
/// edit them in the planner. "Match (sub)" is new here; the API replaces both match templates with this season's own appearances.
/// </summary>
public static class PlannerTemplates
{
    /// <summary>MD-4: strength and small-sided games, 85 min at RPE 6.</summary>
    public static readonly PlannerTemplate MdMinus4 = new("md-4-strength-ssg", "MD-4 Strength / small-sided", "MD-4", 85, 6, 0.40, false);
    /// <summary>MD-3: the week's high-intensity session, 80 min at RPE 7.</summary>
    public static readonly PlannerTemplate MdMinus3 = new("md-3-high-intensity", "MD-3 High-intensity", "MD-3", 80, 7, 0.70, false);
    /// <summary>MD-2: tactical, 65 min at RPE 4.</summary>
    public static readonly PlannerTemplate MdMinus2 = new("md-2-tactical", "MD-2 Tactical", "MD-2", 65, 4, 0.30, false);
    /// <summary>MD-1: activation, 50 min at RPE 3.</summary>
    public static readonly PlannerTemplate MdMinus1 = new("md-1-activation", "MD-1 Activation", "MD-1", 50, 3, 0.15, false);
    /// <summary>A full match: 94 min (with stoppage time) at RPE 8.</summary>
    public static readonly PlannerTemplate Match = new("match", "Match", "MD", 94, 8, 1.0, true);
    /// <summary>A substitute appearance: 30 min at RPE 7 by default; the API replaces it with this season's own sub appearances.</summary>
    public static readonly PlannerTemplate MatchSub = new("match-sub", "Match (sub)", "MD", 30, 7, 0.35, true);
    /// <summary>MD+1 recovery for players with 45+ match minutes, 50 min at RPE 2.</summary>
    public static readonly PlannerTemplate Recovery = new("md+1-recovery", "MD+1 Recovery", "MD+1", 50, 2, 0.05, false);
    /// <summary>MD+1 top-up for unused or low-minute substitutes, 50 min at RPE 6.</summary>
    public static readonly PlannerTemplate TopUp = new("md+1-top-up", "MD+1 Top-up", "MD+1", 50, 6, 0.50, false);
    /// <summary>A day off: no session, load 0.</summary>
    public static readonly PlannerTemplate Off = new("off", "Off", "", 0, 0, 0, false);

    /// <summary>Every template, heaviest expected load first.</summary>
    public static IReadOnlyList<PlannerTemplate> All { get; } =
        [.. new[] { MdMinus4, MdMinus3, MdMinus2, MdMinus1, Match, MatchSub, Recovery, TopUp, Off }.OrderByDescending(t => t.ExpectedLoadAu)];
}
