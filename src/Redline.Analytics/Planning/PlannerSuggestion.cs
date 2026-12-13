using Redline.Analytics.Load;

namespace Redline.Analytics.Planning;

/// <summary>How a plan scores for one athlete: lower is better, compared in this order.</summary>
/// <param name="RapidIncreaseDays">Planned days above the review marker (1.5 by default).</param>
/// <param name="AboveTypicalDays">Planned days above the typical range (1.3 by default).</param>
/// <param name="FlaggedDays">Planned days with any load flag: the review marker, or a note (week-on-week change, monotony).</param>
public readonly record struct PlanScore(int RapidIncreaseDays, int AboveTypicalDays, int FlaggedDays) : IComparable<PlanScore>
{
    /// <summary>The score of a projection.</summary>
    public static PlanScore Of(LoadProjectionResult p) => new(p.RapidIncreasePlannedDays, p.AboveTypicalPlannedDays, p.FlaggedPlannedDays);

    /// <summary>True when nothing is above the typical range and nothing is flagged.</summary>
    public bool IsClear => RapidIncreaseDays == 0 && AboveTypicalDays == 0 && FlaggedDays == 0;

    /// <inheritdoc />
    public int CompareTo(PlanScore other) =>
        (RapidIncreaseDays, AboveTypicalDays, FlaggedDays).CompareTo((other.RapidIncreaseDays, other.AboveTypicalDays, other.FlaggedDays));
}

/// <summary>A suggested change to one athlete's plan, with the numbers behind it.</summary>
/// <param name="Date">The day to change.</param>
/// <param name="FromTemplateKey">The planned template.</param>
/// <param name="ToTemplateKey">The lighter template suggested.</param>
/// <param name="FromLoadAu">Expected load of the planned template (AU).</param>
/// <param name="ToLoadAu">Expected load of the suggested template (AU).</param>
/// <param name="Before">The plan's score as planned.</param>
/// <param name="After">The plan's score after the swap.</param>
/// <param name="PeakAcwrBefore">Highest EWMA ratio on a planned day, as planned.</param>
/// <param name="PeakAcwrAfter">Highest EWMA ratio after the swap.</param>
public sealed record PlanSuggestion(
    DateOnly Date,
    string FromTemplateKey,
    string ToTemplateKey,
    int FromLoadAu,
    int ToLoadAu,
    PlanScore Before,
    PlanScore After,
    double? PeakAcwrBefore,
    double? PeakAcwrAfter);

/// <summary>
/// "Apply suggestion" (brief §4.4): a deterministic rule, always shown with its numbers. It is a suggestion for staff,
/// not a decision, and it never touches a match (selection is the coach's call).
/// </summary>
public static class PlannerSuggestion
{
    /// <summary>The rule, worded for the UI. A lighter session must also not raise high-speed running (a "lighter" swap that adds HSR would be the wrong lesson).</summary>
    public const string Rule =
        "For a player above the typical range: try one lighter template on one training day and pick the swap that leaves the " +
        "fewest days above the review marker, then above the typical range, then with a note; on a tie, the one that cuts the " +
        "least load, then the earliest day. It never raises the projected peak, never adds a day below the typical range, " +
        "never adds high-speed running, and never changes a match.";

    /// <summary>
    /// Only for a plan with days above the typical range (brief §4.4: suggestions are for flagged players). For every
    /// planned training day (heaviest first) and every lighter non-match template with no more high-speed running
    /// (from <paramref name="templates"/>, i.e. the values the planner shows), re-run the projection with that single swap and score it
    /// (<see cref="PlanScore"/>). A swap is only eligible if it doesn't raise the projected peak and doesn't add a day
    /// below the typical range (cutting load from an under-loaded player is the wrong lesson). Return the best eligible
    /// swap that beats the plan as it is (ties: smallest load cut, then earliest day), or null.
    /// </summary>
    public static PlanSuggestion? Suggest(
        IReadOnlyList<SessionLoadInput> history,
        DateOnly historyStart,
        DateOnly asOf,
        IReadOnlyList<PlannedSessionInput> plan,
        IReadOnlyList<PlannerTemplate> templates,
        AnalyticsConfig config)
    {
        var current = LoadProjection.Project(history, historyStart, asOf, plan, config, consented: true, historyDaysShown: 0);
        var before = PlanScore.Of(current);
        if (current.AboveTypicalPlannedDays == 0)
        {
            return null;
        }
        var byKey = templates.ToDictionary(t => t.Key);
        bool IsMatch(string key) => byKey.TryGetValue(key, out var t) && t.IsMatch;

        PlanSuggestion? best = null;
        var candidates = plan.Select((p, i) => (Session: p, Index: i))
            .Where(c => c.Session.LoadAu > 0 && !IsMatch(c.Session.TemplateKey))
            .OrderByDescending(c => c.Session.LoadAu).ThenBy(c => c.Session.Date);
        foreach (var (session, index) in candidates)
        {
            double hsrShare = byKey.TryGetValue(session.TemplateKey, out var planned) ? planned.HsrShareOfMatch : double.MaxValue;
            foreach (var lighter in templates.Where(t => !t.IsMatch && t.Key != session.TemplateKey && t.ExpectedLoadAu < session.LoadAu
                         && t.HsrShareOfMatch <= hsrShare).OrderByDescending(t => t.ExpectedLoadAu))
            {
                var swapped = plan.ToList();
                swapped[index] = new PlannedSessionInput(session.Date, lighter.Key, lighter.DurationMin, lighter.Rpe);
                var after = LoadProjection.Project(history, historyStart, asOf, swapped, config, consented: true, historyDaysShown: 0);
                var score = PlanScore.Of(after);
                bool raisesPeak = (after.PeakAcwrEwma ?? 0) > (current.PeakAcwrEwma ?? 0);
                bool underLoads = after.BelowTypicalPlannedDays > current.BelowTypicalPlannedDays;
                if (score.CompareTo(before) >= 0 || raisesPeak || underLoads)
                {
                    continue;
                }
                var candidate = new PlanSuggestion(session.Date, session.TemplateKey, lighter.Key, session.LoadAu, lighter.ExpectedLoadAu,
                    before, score, current.PeakAcwrEwma, after.PeakAcwrEwma);
                if (best is null || Better(candidate, best))
                {
                    best = candidate;
                }
            }
        }
        return best;
    }

    private static bool Better(PlanSuggestion a, PlanSuggestion b)
    {
        int byScore = a.After.CompareTo(b.After);
        if (byScore != 0)
        {
            return byScore < 0;
        }
        int cutA = a.FromLoadAu - a.ToLoadAu, cutB = b.FromLoadAu - b.ToLoadAu;
        if (cutA != cutB)
        {
            return cutA < cutB;
        }
        return a.Date < b.Date;
    }
}
