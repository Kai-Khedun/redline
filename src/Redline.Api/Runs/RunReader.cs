using System.Globalization;
using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Api.Contracts;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Runs;

/// <summary>Turns an uploaded GPX, TCX or vest CSV into a run for the stadium. The API and the online copy (Redline.Browser) share it.</summary>
public static class RunReader
{
    private const int MaxFileCharacters = 10_000_000;
    private const int MaxPathPoints = 5000;
    private const int MaxNameLength = 60;

    /// <summary>Reads a run, or returns null and says in plain words what is wrong with the file.</summary>
    public static RunDto? Read(RunUploadDto request, AnalyticsConfig config, out string? problem)
    {
        problem = null;
        if (string.IsNullOrEmpty(request.Content) || request.Content.Length > MaxFileCharacters)
        {
            problem = "The file is empty or larger than 10 MB.";
            return null;
        }
        try
        {
            string fileName = request.FileName ?? "";
            var file = RunFileReader.Read(fileName, request.Content);
            // From here on there are only metres from the first point: where in the world it was is gone.
            var origin = file.Fixes[0];
            var fixes = file.Fixes.Select(f =>
            {
                var (x, y) = GpsRun.ToMetres(origin.LatitudeDeg, origin.LongitudeDeg, f.LatitudeDeg, f.LongitudeDeg);
                return new LocalFix(f.TimeS, x, y, f.AccuracyM);
            }).ToList();
            var run = GpsRun.FromFixes(fixes);
            if (run.Path.Count < 2)
            {
                problem = "There weren't enough usable positions in that recording.";
                return null;
            }
            string name = string.IsNullOrWhiteSpace(request.Name) ? Path.GetFileNameWithoutExtension(fileName) : request.Name;
            name = string.IsNullOrWhiteSpace(name) ? "My run" : name.Trim();
            return ToDto(run, name.Length > MaxNameLength ? name[..MaxNameLength] : name, file, config);
        }
        catch (RunFileException e)
        {
            problem = e.Message;
            return null;
        }
    }

    private static double Kmh(double ms) => Math.Round(ms * AnalyticsDefaults.KmhPerMs, 1);

    private static RunDto ToDto(GpsRunResult run, string name, RunFile file, AnalyticsConfig config)
    {
        // Fast recordings (a vest) go through the same engine as the match replay for distance, high-speed running and
        // sprints. It smooths positions itself, so it gets the cleaned fixes, never the smoothed path: twice would hide sprints.
        var load = run.SprintsAreReliable
            ? ExternalLoad.FromPositions(GpsRun.OnEvenClock(run.Cleaned, run.SampleRateHz), run.SampleRateHz, config)
            : null;
        int every = Math.Max(1, (int)Math.Ceiling(run.Path.Count / (double)MaxPathPoints));
        var points = run.Path.Where((p, i) => i % every == 0 || p.StartsSegment || i == run.Path.Count - 1).ToList();
        string note = run.SprintsAreReliable
            ? string.Create(CultureInfo.InvariantCulture, $"Recorded {run.SampleRateHz:0} times a second, like a club's vest, so sprints can be measured.")
            : "Recorded too slowly to measure single sprints, so none are shown. Distance is good on a steady run in the open, and reads low with lots of tight turns. Short bursts read a little slow.";
        var zones = load is null
            ? GpsRun.Zones(run.Path, config.HsrThresholdMs)
            : new ZoneDistances(load.WalkDistanceM, load.JogDistanceM, load.RunDistanceM, load.HsrDistanceM + load.SprintDistanceM);
        return new RunDto(null, name, file.Source, file.StartedOn, Math.Round(run.DurationS), Math.Round(run.MovingS), Math.Round(load?.TotalDistanceM ?? run.DistanceM),
            run.FastestMs is { } f ? Math.Round(f * AnalyticsDefaults.KmhPerMs, 1) : null, run.FastestStartS, Math.Round(run.SampleRateHz, 1),
            run.MedianAccuracyM is { } a ? Math.Round(a, 1) : null, run.SprintsAreReliable, load is null ? null : Math.Round(load.HsrDistanceM), load?.SprintEfforts, run.DroppedFixes, note,
            new RunPathDto([.. points.Select(p => Math.Round(p.TimeS, 1))], [.. points.Select(p => Math.Round(p.X, 1))], [.. points.Select(p => Math.Round(p.Y, 1))],
                [.. points.Select(p => Math.Round(p.SpeedMs * AnalyticsDefaults.KmhPerMs, 1))], [.. points.Select((p, i) => (p, i)).Where(q => q.p.StartsSegment).Select(q => q.i)]),
            new RunZonesDto(Math.Round(zones.WalkM), Math.Round(zones.JogM), Math.Round(zones.RunM), Math.Round(zones.FastM),
                Kmh(AnalyticsDefaults.WalkMaxSpeedMs), Kmh(AnalyticsDefaults.JogMaxSpeedMs), Kmh(config.HsrThresholdMs)));
    }
}
