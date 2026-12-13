using Redline.Analytics.Growth;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

public class GrowthVelocityTests
{
    [Fact]
    public void Velocity_is_annualised_between_the_latest_and_an_earlier_measurement_60_plus_days_before()
    {
        // 176.0 cm → 178.2 cm over 243 days (the 30-day-old 177.9 cm reading is too close to use as "earlier"):
        // 2.2 / (243 / 365.25) = 3.3068 cm/yr → not rapid (> 7.2).
        var points = new[] { new GrowthPoint(Day(1), 176.0), new GrowthPoint(Day(214), 177.9), new GrowthPoint(Day(244), 178.2) };
        var result = GrowthVelocity.Latest(points, Config);
        Assert.Equal(MetricAvailability.Available, result.Availability);
        Assert.Equal(Day(1), result.From);
        Assert.Equal(3.3068, result.VelocityCmPerYear!.Value, 4);
        Assert.False(result.IsRapid);
    }

    [Fact]
    public void Fast_growth_adds_the_rapid_note()
    {
        // 4 cm in 120 days = 4 / (120 / 365.25) = 12.175 cm/yr > 7.2.
        var points = new[] { new GrowthPoint(Day(1), 160), new GrowthPoint(Day(121), 164) };
        Assert.True(GrowthVelocity.Latest(points, Config).IsRapid);
    }

    [Fact]
    public void Needs_two_measurements_far_enough_apart()
    {
        Assert.Equal(MetricAvailability.BuildingBaseline, GrowthVelocity.Latest([new GrowthPoint(Day(1), 170)], Config).Availability);
        var close = new[] { new GrowthPoint(Day(1), 170), new GrowthPoint(Day(30), 170.5) };
        Assert.Equal(MetricAvailability.BuildingBaseline, GrowthVelocity.Latest(close, Config).Availability);
    }
}
