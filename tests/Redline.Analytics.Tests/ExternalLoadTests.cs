using Redline.Analytics.External;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

/// <summary>
/// Trajectories with known answers. A Savitzky–Golay derivative is exact for straight lines and parabolas, so constant
/// speeds and constant accelerations can be checked by hand.
/// </summary>
public class ExternalLoadTests
{
    private const double Hz = 10;

    /// <summary>x(t) for t = 0, 0.1, … with y = 0.</summary>
    private static List<PositionSample> Track(int samples, Func<double, double> x) =>
        [.. Enumerable.Range(0, samples).Select(i => new PositionSample(i / Hz, x(i / Hz), 0))];

    [Fact]
    public void Constant_6_m_per_s_for_20_s_is_all_hsr()
    {
        // 201 samples = 200 intervals × 0.1 s × 6 m/s = 120 m. 6 m/s (21.6 km/h) is above 5.5 and below 7.0.
        var result = ExternalLoad.FromPositions(Track(201, t => 6 * t), Hz, Config, maxSprintSpeedMs: 9.0);

        Assert.Equal(120, result.TotalDistanceM, 6);
        Assert.Equal(120, result.HsrDistanceM, 6);
        Assert.Equal(0, result.SprintDistanceM);
        Assert.Equal(1, result.HsrEfforts);
        Assert.Equal(0, result.SprintEfforts);
        Assert.Equal(6, result.MaxSpeedMs, 9);
        Assert.Equal(66.6667, result.MaxSpeedPctOfMss!.Value, 4); // 6 / 9
        Assert.Equal(20.0 / 60, result.DurationMin, 9);
        Assert.Equal(360, result.MetresPerMinute, 6);
        Assert.Equal(0, result.Accels);
        Assert.Equal(0, result.Decels);
        Assert.Equal(0, result.RejectedSamples);
        Assert.Equal(10, result.SampleRateHz);
    }

    [Fact]
    public void Constant_8_m_per_s_for_10_s_is_all_sprint()
    {
        // 8 m/s = 28.8 km/h: sprint distance 100 intervals × 0.8 m = 80 m, HSR band 0 (sprint excluded).
        var result = ExternalLoad.FromPositions(Track(101, t => 8 * t), Hz, Config);
        Assert.Equal(80, result.SprintDistanceM, 6);
        Assert.Equal(0, result.HsrDistanceM, 6);
        Assert.Equal(1, result.SprintEfforts);
        Assert.Equal(1, result.HsrEfforts);
        Assert.Null(result.MaxSpeedPctOfMss);
    }

    [Fact]
    public void Hsr_plus_sprint_equals_all_distance_above_the_hsr_threshold()
    {
        // 10 s at 6 m/s then 10 s at 8 m/s: every sample is above 5.5 m/s, so HSR band + sprint = total.
        var result = ExternalLoad.FromPositions(Track(201, t => t <= 10 ? 6 * t : 60 + 8 * (t - 10)), Hz, Config);
        Assert.Equal(result.TotalDistanceM, result.HsrDistanceM + result.SprintDistanceM, 9);
        Assert.Equal(140, result.TotalDistanceM, 0);
        Assert.InRange(result.SprintDistanceM, 78, 82);
    }

    [Fact]
    public void Constant_acceleration_then_deceleration_counts_one_of_each()
    {
        // From rest at 4 m/s² for 2 s (x = 2t², v = 4t, reaching 8 m/s), then 2 s at −4 m/s² back to rest.
        // The SG derivative is exact for parabolas, so the accel reads 4 m/s² (> 3) for well over 0.5 s.
        static double X(double t) => t <= 2 ? 2 * t * t : 8 + 8 * (t - 2) - 2 * (t - 2) * (t - 2);
        var result = ExternalLoad.FromPositions(Track(41, X), Hz, Config);

        Assert.Equal(1, result.Accels);
        Assert.Equal(1, result.Decels);
        Assert.InRange(result.MaxSpeedMs, 7.0, 8.0);
    }

    [Fact]
    public void Impossible_speeds_are_rejected_as_tracking_errors()
    {
        // Sample 100 jumps 10 m (100 m/s). It is rejected, which splits the run into two 100-sample segments:
        // 99 + 99 intervals × 0.6 m = 118.8 m, and 1 sample (0.1 s) untracked.
        var samples = Track(201, t => 6 * t);
        samples[100] = samples[100] with { XM = samples[100].XM + 10 };
        var result = ExternalLoad.FromPositions(samples, Hz, Config);

        Assert.Equal(1, result.RejectedSamples);
        Assert.Equal(118.8, result.TotalDistanceM, 6);
        Assert.Equal(0.1, result.UntrackedSeconds, 9);
        Assert.Equal(2, result.HsrEfforts);
        Assert.True(result.MaxSpeedMs < 12);
    }

    [Fact]
    public void Missing_positions_split_segments_and_short_segments_are_ignored()
    {
        // 30 tracked samples, 5 off camera, 4 tracked (too short for a 7-point window), 1 off, 30 tracked.
        var samples = Track(70, t => 6 * t);
        for (int i = 30; i < 35; i++)
        {
            samples[i] = samples[i] with { XM = null, YM = null };
        }
        samples[39] = samples[39] with { XM = null };
        var result = ExternalLoad.FromPositions(samples, Hz, Config);

        Assert.Equal(2 * 29 * 0.6, result.TotalDistanceM, 6); // two 30-sample segments
        Assert.Equal(1.0, result.UntrackedSeconds, 9);          // 5 + 4 + 1 samples
    }

    [Fact]
    public void Edge_cases()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ExternalLoad.FromPositions([], 0, Config));
        var empty = ExternalLoad.FromPositions([], Hz, Config);
        Assert.Equal(0, empty.TotalDistanceM);
        Assert.Equal(0, empty.MetresPerMinute);
    }

    [Fact]
    public void Efforts_need_the_minimum_dwell()
    {
        // At 10 Hz: 4 intervals above (0.4 s) is not an HSR effort (needs 0.5 s); 5 intervals (0.5 s) is.
        double[] speed = [5, 6, 6, 6, 6, 5, 6, 6, 6, 6, 6, 5, 5];
        var runs = ExternalLoad.Efforts(speed, speed.Length - 1, i => speed[i] > 5.5, 0.5, 0.1);
        Assert.Equal([(6, 5)], runs);

        // A run still open at the end of the series is closed and counted.
        double[] open = [5, 6, 6, 6, 6, 6, 6];
        Assert.Single(ExternalLoad.Efforts(open, open.Length, i => open[i] > 5.5, 0.5, 0.1));
    }
}
