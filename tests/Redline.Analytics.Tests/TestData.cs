using Redline.Analytics.Load;

namespace Redline.Analytics.Tests;

/// <summary>Small builders so each test reads like its worked example.</summary>
internal static class TestData
{
    public static readonly DateOnly Day1 = new(2026, 1, 1);

    public static DateOnly Day(int n) => Day1.AddDays(n - 1);

    public static AnalyticsConfig Config => AnalyticsConfig.Default;

    /// <summary>One rated session per day with load = the given AU (RPE 5 × AU/5 minutes); 0 = rest day (no session).</summary>
    public static List<SessionLoadInput> Sessions(params int[] dailyLoadsAu)
    {
        var sessions = new List<SessionLoadInput>();
        for (int i = 0; i < dailyLoadsAu.Length; i++)
        {
            if (dailyLoadsAu[i] > 0)
            {
                sessions.Add(new SessionLoadInput(Day(i + 1), dailyLoadsAu[i] / 5, 5));
            }
        }
        return sessions;
    }

    public static IReadOnlyList<DailyLoad> Series(params int[] dailyLoadsAu) =>
        DailyLoadSeries.Build(Sessions(dailyLoadsAu), Day1, Day(dailyLoadsAu.Length), Config);

    public static int[] Repeat(int[] week, int times) => [.. Enumerable.Repeat(week, times).SelectMany(w => w)];
}
