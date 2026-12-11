using System.Security.Cryptography;
using System.Text;
using Redline.Domain;
using Redline.Seeder.Generation;

namespace Redline.Seeder.Tests;

/// <summary>The default dataset (seed 2026, 20 weeks), generated once and shared by all tests.</summary>
internal static class Generated
{
    private static readonly Lazy<SeedDataset> LazyDefault = new(() => SeasonGenerator.Generate(GeneratorSettings.Default));

    public static SeedDataset Default => LazyDefault.Value;

    /// <summary>A SHA-256 over every generated row's values, to prove determinism.</summary>
    public static string Fingerprint(SeedDataset data)
    {
        var sb = new StringBuilder();
        foreach (var a in data.Athletes)
        {
            sb.Append($"A|{a.FullName}|{a.Position}|{a.DateOfBirth}|{a.ShirtNumber}|{a.Status}|{a.JoinedOn}\n");
        }
        foreach (var p in data.Participations)
        {
            sb.Append($"P|{p.Session.Date}|{p.Session.Title}|{p.Athlete.FullName}|{p.DurationMin}|{p.Rpe}\n");
        }
        foreach (var g in data.GpsSummaries)
        {
            sb.Append($"G|{g.Session.Date}|{g.Athlete.FullName}|{g.TotalDistanceM:R}|{g.HsrDistanceM:R}|{g.SprintDistanceM:R}|{g.Accels}|{g.Decels}|{g.MaxSpeedMs:R}|{g.DataQuality}\n");
        }
        foreach (var w in data.WellnessEntries)
        {
            sb.Append($"W|{w.Date}|{w.Athlete.FullName}|{w.Fatigue}{w.Sleep}{w.Soreness}{w.Stress}{w.Mood}|{w.SleepHours:R}\n");
        }
        foreach (var h in data.HrvReadings)
        {
            sb.Append($"H|{h.Date}|{h.Athlete.FullName}|{h.RmssdMs:R}|{h.RestingHr}\n");
        }
        foreach (var c in data.CmjTests)
        {
            sb.Append($"C|{c.Date}|{c.Athlete.FullName}|{c.JumpHeightCm:R}|{c.RsiMod:R}\n");
        }
        foreach (var c in data.ConsentRecords)
        {
            sb.Append($"K|{c.Athlete.FullName}|{c.ConsentType}|{c.Granted}|{c.TimestampUtc:O}|{c.GivenBy}\n");
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}

/// <summary>
/// Test-only load maths used to check that the storylines produce the intended signals.
/// Formulas from docs/research/sport-science-notes.md §2 (Williams et al. 2017; Windt &amp; Gabbett 2019).
/// Phase 2 replaces this with the real Redline.Analytics engine.
/// </summary>
internal static class StorylineMath
{
    /// <summary>
    /// EWMA_today = load_today × λ + (1 − λ) × EWMA_yesterday, λ = 2/(N+1).
    /// Seeded with the mean of the first N days (an assumption: Williams 2017 does not specify the seed).
    /// </summary>
    public static double Ewma(IReadOnlyList<int> dailyLoads, int windowDays)
    {
        double lambda = 2.0 / (windowDays + 1);
        double ewma = dailyLoads.Take(windowDays).Average();
        for (int i = windowDays; i < dailyLoads.Count; i++)
        {
            ewma = dailyLoads[i] * lambda + (1 - lambda) * ewma;
        }
        return ewma;
    }

    /// <summary>ACWR (EWMA) = EWMA_acute(N = 7) / EWMA_chronic(N = 28) on the last day of the series.</summary>
    public static double AcwrEwma(IReadOnlyList<int> dailyLoads) => Ewma(dailyLoads, 7) / Ewma(dailyLoads, 28);

    /// <summary>Uncoupled rolling ACWR = last-7-day load / mean weekly load of weeks 2–4 before today.</summary>
    public static double AcwrUncoupled(IReadOnlyList<int> dailyLoads)
    {
        int n = dailyLoads.Count;
        double acute = dailyLoads.Skip(n - 7).Sum();
        double chronicWeekly = dailyLoads.Skip(n - 28).Take(21).Sum() / 3.0;
        return acute / chronicWeekly;
    }

    /// <summary>z = (x − mean(baseline)) / max(SD(baseline), floor). Sample SD.</summary>
    public static double Z(double today, IReadOnlyList<double> baseline, double sdFloor)
    {
        double mean = baseline.Average();
        double sd = Math.Sqrt(baseline.Sum(v => (v - mean) * (v - mean)) / (baseline.Count - 1));
        return (today - mean) / Math.Max(sd, sdFloor);
    }

    public static IReadOnlyList<int> DailyLoads(SeedDataset data, Athlete athlete) => [.. data.DailyLoads(athlete).Values];
}
