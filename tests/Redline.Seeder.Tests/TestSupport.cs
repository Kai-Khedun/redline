using System.Security.Cryptography;
using System.Text;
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
