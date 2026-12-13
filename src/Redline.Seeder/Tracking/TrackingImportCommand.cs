using System.Diagnostics;
using Redline.Infrastructure.Tracking;

namespace Redline.Seeder.Tracking;

/// <summary>
/// <c>Redline.Seeder import-tracking</c>: converts open tracking data into Redline's normalised format with fictional
/// names. Examples:
/// <code>
/// import-tracking --source skillcorner --match 2017461_match.json --tracking 2017461_tracking_extrapolated.jsonl --out data/tracking/skillcorner-2017461
/// import-tracking --source metrica --home Sample_Game_1_RawTrackingData_Home_Team.csv --away Sample_Game_1_RawTrackingData_Away_Team.csv --out data/tracking/metrica-game-1
/// </code>
/// </summary>
internal static class TrackingImportCommand
{
    public const string Verb = "import-tracking";

    public const string Usage =
        "Usage: Redline.Seeder import-tracking --source skillcorner --match <match.json> --tracking <tracking.jsonl> --out <folder>\n" +
        "       Redline.Seeder import-tracking --source metrica --home <home.csv> --away <away.csv> --out <folder>";

    public static int Run(string[] args, TextWriter log)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                log.WriteLine(Usage);
                return 64;
            }
            options[args[i][2..]] = args[++i];
        }

        ITrackingImporter importer;
        switch (options.GetValueOrDefault("source")?.ToLowerInvariant())
        {
            case "skillcorner" when options.ContainsKey("match") && options.ContainsKey("tracking") && options.ContainsKey("out"):
                importer = new SkillCornerImporter(options["match"], options["tracking"]);
                break;
            case "metrica" when options.ContainsKey("home") && options.ContainsKey("away") && options.ContainsKey("out"):
                importer = new MetricaImporter(options["home"], options["away"]);
                break;
            default:
                log.WriteLine(Usage);
                return 64;
        }

        var clock = Stopwatch.StartNew();
        var tracking = FictionalNames.Apply(importer.Import());
        TrackingStore.Write(options["out"], tracking);

        var m = tracking.Manifest;
        int positions = tracking.Frames.Sum(f => f.Players.Count);
        int detected = tracking.Frames.Sum(f => f.Players.Count(p => p.IsDetected));
        int periodFrames = m.Periods.Sum(p => p.EndFrame - p.StartFrame + 1);
        log.WriteLine($"Imported {m.Source} match {m.SourceMatchId}: {tracking.Frames.Count} frames at {m.FrameRateHz} Hz, {m.Players.Count} players, " +
            $"{tracking.Frames.Count * 100.0 / periodFrames:0.0}% of playing time tracked, {detected * 100.0 / Math.Max(1, positions):0.0}% of positions detected " +
            $"({clock.Elapsed.TotalSeconds:0.0} s) → {Path.GetFullPath(options["out"])}");
        return 0;
    }
}
