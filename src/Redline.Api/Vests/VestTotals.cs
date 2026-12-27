using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Vests;

/// <summary>What is kept of a vest recording: totals, never positions.</summary>
public sealed record VestTotals(ExternalLoadResult Load, double TopSpeedMs, RecordingCoverage Coverage);

/// <summary>Turns a vest's positions into session totals, with the same engine as the match replay.</summary>
public static class VestReading
{
    /// <summary>If more of the file than this has to be thrown away, its clock or its positions can't be trusted.</summary>
    private const double MaxDroppedShare = 0.2;
    private const double ShortestMin = 1;
    public const double LongestMin = 240;

    /// <summary>The totals, or null with a plain reason.</summary>
    public static VestTotals? Totals(IReadOnlyList<FileFix> recorded, AnalyticsConfig config, out string? problem)
    {
        // From here on there are only metres from the first position: where in the world it was is gone.
        var origin = recorded[0];
        var fixes = recorded.Select(f =>
        {
            var (x, y) = GpsRun.ToMetres(origin.LatitudeDeg, origin.LongitudeDeg, f.LatitudeDeg, f.LongitudeDeg);
            return new LocalFix(f.TimeS, x, y, f.AccuracyM);
        }).ToList();
        var run = GpsRun.FromFixes(fixes);
        problem = run.DroppedFixes > MaxDroppedShare * fixes.Count ? "Too many readings are out of order or impossible, so the totals would be wrong."
            : !run.SprintsAreReliable ? $"Recorded {run.SampleRateHz:0.#} times a second. Fast running can only be measured from {AnalyticsDefaults.GpsSprintMinRateHz:0} times a second."
            : null;
        if (problem is not null)
        {
            return null;
        }
        var load = ExternalLoad.FromPositions(GpsRun.OnEvenClock(run.Cleaned, run.SampleRateHz), run.SampleRateHz, config, standingSpeedMs: AnalyticsDefaults.GpsStandingSpeedMs);
        var coverage = RecordingQuality.Of(run.Cleaned, run.SampleRateHz);
        problem = coverage.SessionMin < ShortestMin ? "Shorter than a minute."
            : coverage.SessionMin > LongestMin ? "Longer than four hours. Export one session at a time."
            : load.MaxSpeedMs is null || load.MaxSpeedMs >= config.MaxPlausibleSpeedMs ? "There isn't one clean second in it to measure a top speed from."
            : null;
        return problem is null ? new VestTotals(load, load.MaxSpeedMs!.Value, coverage) : null;
    }
}
