namespace Redline.Analytics.Growth;

/// <summary>One standing-height measurement.</summary>
/// <param name="Date">Measurement date.</param>
/// <param name="HeightCm">Standing height (cm).</param>
public sealed record GrowthPoint(DateOnly Date, double HeightCm);

/// <summary>Latest growth velocity for a youth athlete.</summary>
/// <param name="Availability">BuildingBaseline until two measurements at least 60 days apart exist.</param>
/// <param name="VelocityCmPerYear">Annualised height change between the two measurements.</param>
/// <param name="From">Earlier measurement used.</param>
/// <param name="To">Latest measurement.</param>
/// <param name="IsRapid">Velocity above the rapid-growth note threshold (7.2 cm/yr).</param>
public sealed record GrowthVelocityResult(MetricAvailability Availability, double? VelocityCmPerYear, DateOnly? From, DateOnly? To, bool IsRapid);

/// <summary>
/// Youth growth tracker (research notes §8.4; Monasterio et al. 2024). Shown to medical staff and the athlete only,
/// never on squad leaderboards.
/// </summary>
public static class GrowthVelocity
{
    /// <summary>
    ///   velocity (cm/yr) = (latest height − earlier height) / (days between them / 365.25)
    /// using the latest measurement and the most recent earlier one at least 60 days before it (short intervals are
    /// dominated by measurement error). "Rapid" when velocity &gt; 7.2 cm/yr.
    /// </summary>
    /// <param name="measurements">All the athlete's height measurements.</param>
    /// <param name="config">Interval and rapid-growth threshold.</param>
    public static GrowthVelocityResult Latest(IEnumerable<GrowthPoint> measurements, AnalyticsConfig config)
    {
        var ordered = measurements.OrderBy(m => m.Date).ToList();
        if (ordered.Count < 2)
        {
            return new GrowthVelocityResult(MetricAvailability.BuildingBaseline, null, null, ordered.LastOrDefault()?.Date, false);
        }
        var latest = ordered[^1];
        var earlier = ordered.LastOrDefault(m => latest.Date.DayNumber - m.Date.DayNumber >= config.GrowthMinIntervalDays);
        if (earlier is null)
        {
            return new GrowthVelocityResult(MetricAvailability.BuildingBaseline, null, null, latest.Date, false);
        }
        double years = (latest.Date.DayNumber - earlier.Date.DayNumber) / 365.25;
        double velocity = (latest.HeightCm - earlier.HeightCm) / years;
        return new GrowthVelocityResult(MetricAvailability.Available, velocity, earlier.Date, latest.Date, velocity > config.RapidGrowthCmPerYear);
    }
}
