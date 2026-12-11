using Redline.Domain;

namespace Redline.Seeder.Model;

/// <summary>One calendar day of the generated block.</summary>
/// <param name="Index">Day index, 0 = first day.</param>
/// <param name="Date">Calendar date.</param>
/// <param name="Code">Microcycle code relative to the surrounding matches.</param>
/// <param name="IsMatch">True on match days.</param>
/// <param name="IsMidweekMatch">True for the three Wednesday fixtures.</param>
/// <param name="Opponent">Opponent on match days.</param>
internal sealed record DayInfo(int Index, DateOnly Date, MatchDayCode Code, bool IsMatch, bool IsMidweekMatch, string? Opponent);

/// <summary>
/// Fixtures: every Saturday, plus three Wednesday fixtures (congested weeks, brief §3).
/// The last Wednesday fixture is the demo's "today" (as-of date), right after Sipho's spike.
/// </summary>
internal sealed class FixtureCalendar
{
    /// <summary>Wednesday fixtures, as days before the as-of date (0 = the as-of Wednesday itself).</summary>
    public static readonly IReadOnlyList<int> MidweekFixturesDaysBeforeAsOf = [91, 42, 0];

    public FixtureCalendar(DateOnly firstDate, int dayCount)
    {
        var dates = Enumerable.Range(0, dayCount).Select(firstDate.AddDays).ToList();
        DateOnly asOf = dates[^1];
        var midweek = MidweekFixturesDaysBeforeAsOf.Select(n => asOf.AddDays(-n)).ToHashSet();

        var matchIndices = new List<int>();
        for (int i = 0; i < dayCount; i++)
        {
            if (dates[i].DayOfWeek == DayOfWeek.Saturday || midweek.Contains(dates[i]))
            {
                matchIndices.Add(i);
            }
        }

        var days = new List<DayInfo>(dayCount);
        int matchNumber = 0;
        for (int i = 0; i < dayCount; i++)
        {
            bool isMatch = matchIndices.Contains(i);
            string? opponent = isMatch ? Roster.Opponents[matchNumber++ % Roster.Opponents.Count] : null;
            days.Add(new DayInfo(i, dates[i], CodeFor(i, matchIndices), isMatch, isMatch && midweek.Contains(dates[i]), opponent));
        }
        Days = days;
    }

    public IReadOnlyList<DayInfo> Days { get; }

    /// <summary>
    /// MD on match days; MD+1 the day after a match; otherwise MD−k where k = days to the next match (k ≤ 4);
    /// a day with no match within 4 days and 2 days after one is MD+2 (day off).
    /// In congested weeks MD+1 wins over MD−2 (recovery comes first).
    /// </summary>
    private static MatchDayCode CodeFor(int day, List<int> matchIndices)
    {
        if (matchIndices.Contains(day))
        {
            return MatchDayCode.MD;
        }
        int? previous = matchIndices.Where(m => m < day).Select(m => (int?)m).LastOrDefault();
        int? next = matchIndices.Where(m => m > day).Select(m => (int?)m).FirstOrDefault();
        int? daysSince = day - previous;
        int? daysUntil = next - day;

        if (daysSince == 1)
        {
            return MatchDayCode.MDPlus1;
        }
        // After the last fixture there is no "next" match inside the block: treat as a normal week (next Saturday).
        int until = daysUntil ?? 7 - ((day - (previous ?? day)) % 7);
        return until switch
        {
            1 => MatchDayCode.MDMinus1,
            2 => MatchDayCode.MDMinus2,
            3 => MatchDayCode.MDMinus3,
            4 => MatchDayCode.MDMinus4,
            _ => MatchDayCode.MDPlus2,
        };
    }
}
