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
        Assert.Equal(6, result.MaxSpeedMs!.Value, 9);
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
        // Peak speed is the best 1 s (10-sample) average, not the instant 8 m/s at t = 2 s. Samples t = 1.5 … 2.4 read
        // 6.0, 6.4, 6.8, 7.2, 7.6, 8.0, 7.6, 7.2, 6.8, 6.4 → mean 7.0; the SG fit rounds the kink at the top a little → 6.9.
        Assert.InRange(result.MaxSpeedMs!.Value, 6.85, 7.0);
    }

    [Fact]
    public void A_single_glitch_is_bridged_so_it_does_not_split_the_run()
    {
        // Sample 100 jumps 10 m (100 m/s) and sample 101 is back on track: the glitch is replaced by the straight line
        // between samples 99 and 101 (exactly the true position here), so the run stays one 20 s HSR effort of 120 m.
        var samples = Track(201, t => 6 * t);
        samples[100] = samples[100] with { XM = samples[100].XM + 10 };
        var result = ExternalLoad.FromPositions(samples, Hz, Config);

        Assert.Equal(1, result.RejectedSamples);
        Assert.Equal(120, result.TotalDistanceM, 6);
        Assert.Equal(0, result.UntrackedSeconds, 9);
        Assert.Equal(1, result.HsrEfforts);
        Assert.Equal(6, result.MaxSpeedMs!.Value, 6);
    }

    [Fact]
    public void A_real_jump_ends_the_segment_and_tracking_resumes_from_the_new_position()
    {
        // From sample 100 on, the player is 10 m further on (e.g. an identity swap). Sample 100 is rejected and dropped;
        // sample 101 starts a new segment. Two 100-sample segments: 99 + 99 intervals × 0.6 m = 118.8 m, 0.1 s untracked.
        var samples = Track(201, t => 6 * t);
        for (int i = 100; i < samples.Count; i++)
        {
            samples[i] = samples[i] with { XM = samples[i].XM + 10 };
        }
        var result = ExternalLoad.FromPositions(samples, Hz, Config);

        Assert.Equal(1, result.RejectedSamples);
        Assert.Equal(118.8, result.TotalDistanceM, 6);
        Assert.Equal(0.1, result.UntrackedSeconds, 9);
        Assert.Equal(2, result.HsrEfforts);
        Assert.Equal(19.8 / 60, result.TrackedMinutes, 9);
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
        Assert.Equal(360, result.MetresPerMinute, 6);           // 34.8 m over 5.8 s tracked, not over the 6.9 s span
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
    public void Peak_speed_only_counts_seconds_the_camera_saw()
    {
        // 6 m/s throughout, but 2 s at 9 m/s while the player was off camera (positions estimated). Peak = best 1 s of
        // camera-seen positions = 6 m/s, not 9. Estimated distance = intervals with an estimated end point: the 20
        // estimated samples (100–119) touch intervals 99–119 = 21 intervals; 99 is at 6 m/s, 100–119 at 9 m/s (SG-smoothed).
        static double X(double t) => t <= 10 ? 6 * t : t <= 12 ? 60 + 9 * (t - 10) : 78 + 6 * (t - 12);
        var samples = Track(201, X);
        for (int i = 100; i < 120; i++)
        {
            samples[i] = samples[i] with { Estimated = true };
        }
        var result = ExternalLoad.FromPositions(samples, Hz, Config, maxSprintSpeedMs: 9.0);
        Assert.InRange(result.MaxSpeedMs!.Value, 6.0, 6.5);              // the SG fit bleeds the step into a few seen samples
        Assert.InRange(result.EstimatedDistanceM, 0.6 + 20 * 0.9 - 1, 0.6 + 20 * 0.9 + 1);
        Assert.Equal(1, result.SprintEfforts);                            // the sprint still counts towards the totals

        // Never seen by the camera: no peak at all ("not seen"), rather than an estimate.
        var unseen = ExternalLoad.FromPositions([.. Track(101, t => 6 * t).Select(p => p with { Estimated = true })], Hz, Config, maxSprintSpeedMs: 9.0);
        Assert.Null(unseen.MaxSpeedMs);
        Assert.Null(unseen.MaxSpeedPctOfMss);
        Assert.Equal(unseen.TotalDistanceM, unseen.EstimatedDistanceM, 9);
        Assert.Null(ExternalLoad.Timeline([.. Track(101, t => 6 * t).Select(p => p with { Estimated = true })], Hz, Config).MaxSpeedMs[^1]);
    }

    [Fact]
    public void Peak_speed_must_be_held_for_a_second()
    {
        // 6 m/s throughout except 0.5 s at 9 m/s in the middle: the instant peak is 9 m/s, but no 1 s window is all 9.
        // Best window = 5 samples at 9 + 5 at 6 → (45 + 30) / 10 = 7.5 m/s (SG smoothing softens the steps slightly).
        static double X(double t) => t <= 10 ? 6 * t : t <= 10.5 ? 60 + 9 * (t - 10) : 64.5 + 6 * (t - 10.5);
        var result = ExternalLoad.FromPositions(Track(201, X), Hz, Config);
        Assert.InRange(result.MaxSpeedMs!.Value, 7.3, 7.6);
    }

    [Fact]
    public void The_smoothing_window_is_set_in_seconds()
    {
        // 0.7 s: 7 samples at 10 Hz, 17.5 → 17 at 25 Hz (largest odd number), and never fewer than 3.
        Assert.Equal(7, ExternalLoad.WindowSamples(0.7, 10));
        Assert.Equal(17, ExternalLoad.WindowSamples(0.7, 25));
        Assert.Equal(3, ExternalLoad.WindowSamples(0.7, 2));

        // Weights k / Σ j²: for 7 samples Σ j² = 9 + 4 + 1 + 0 + 1 + 4 + 9 = 28; for 17 samples Σ j² = 8·9·17/3 = 408.
        Assert.Equal([-3 / 28.0, -2 / 28.0, -1 / 28.0, 0, 1 / 28.0, 2 / 28.0, 3 / 28.0], ExternalLoad.DerivativeWeights(7));
        Assert.Equal(8 / 408.0, ExternalLoad.DerivativeWeights(17)[^1], 12);
    }

    [Fact]
    public void At_25_Hz_a_constant_speed_still_reads_exactly()
    {
        // 6 m/s for 20 s at 25 Hz: 500 intervals × 0.04 s × 6 m/s = 120 m (the SG derivative is exact for a straight line).
        var samples = Enumerable.Range(0, 501).Select(i => new PositionSample(i / 25.0, 6 * i / 25.0, 0)).ToList();
        var result = ExternalLoad.FromPositions(samples, 25, Config);
        Assert.Equal(120, result.TotalDistanceM, 6);
        Assert.Equal(1, result.HsrEfforts);
    }

    [Fact]
    public void Live_timeline_ends_exactly_on_the_post_session_totals()
    {
        // Jog, accelerate into a sprint, decelerate, lose tracking for 2 s, then 10 s of HSR. The running totals at the
        // last sample must equal the post-session summary (brief §4.3 AC: within 1%; here identical).
        static double X(double t) => t switch
        {
            <= 5 => 3 * t,                                                // 5 s jog at 3 m/s
            <= 6.25 => 15 + 3 * (t - 5) + 2 * Math.Pow(t - 5, 2),        // accelerate at 4 m/s² to 8 m/s
            <= 11.25 => 21.875 + 8 * (t - 6.25),                          // 5 s sprint
            <= 13.25 => 61.875 + 8 * (t - 11.25) - 2 * Math.Pow(t - 11.25, 2), // decelerate at −4 m/s² to 0
            _ => 69.875 + 6 * (t - 13.25),                                // HSR
        };
        var samples = Track(301, X);
        for (int i = 140; i < 160; i++)
        {
            samples[i] = samples[i] with { XM = null, YM = null };
        }
        var summary = ExternalLoad.FromPositions(samples, Hz, Config);
        var live = ExternalLoad.Timeline(samples, Hz, Config);

        Assert.Equal(summary.TotalDistanceM, live.DistanceM[^1], 9);
        Assert.Equal(summary.HsrDistanceM, live.HsrDistanceM[^1], 9);
        Assert.Equal(summary.SprintDistanceM, live.SprintDistanceM[^1], 9);
        Assert.Equal(summary.HsrEfforts, live.HsrEfforts[^1]);
        Assert.Equal(summary.SprintEfforts, live.SprintEfforts[^1]);
        Assert.Equal(summary.Accels, live.Accels[^1]);
        Assert.Equal(summary.Decels, live.Decels[^1]);
        Assert.Equal(summary.MaxSpeedMs!.Value, live.MaxSpeedMs[^1]!.Value, 9);
        Assert.Equal(summary.EstimatedDistanceM, live.EstimatedDistanceM[^1], 9);
        Assert.True(summary.SprintEfforts >= 1 && summary.Accels >= 1 && summary.Decels >= 1);
        Assert.Null(live.SpeedMs[150]);                                    // no speed while off camera
        Assert.Equal(1.0, live.DecisionLagS, 9);                           // the 1 s sprint dwell
    }

    [Fact]
    public void Live_band_distance_waits_for_the_dwell()
    {
        // 8 m/s for 10 s. Distance for interval i (0.8 m) is added at sample i + 1; its sprint share only at sample
        // i + 1 + 10, once the run is known to have lasted 1 s (10 intervals). The effort itself counts at sample 10.
        var live = ExternalLoad.Timeline(Track(101, t => 8 * t), Hz, Config);

        Assert.Equal(40, live.DistanceM[50], 6);        // 50 intervals × 0.8 m
        Assert.Equal(32, live.SprintDistanceM[50], 6);  // intervals 0–39 decided by sample 50: 40 × 0.8 m
        Assert.Equal(0, live.SprintEfforts[9]);
        Assert.Equal(1, live.SprintEfforts[10]);
        Assert.Equal(80, live.SprintDistanceM[100], 6); // the end of the segment settles the last 10 intervals
        Assert.Equal(8, live.SpeedMs[50]!.Value, 9);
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

    [Fact]
    public void Every_metre_lands_in_one_zone_and_the_zones_add_up()
    {
        // 10 s at 1 m/s (walk: 10 m), 10 s at 3 (jog: 30 m), 10 s at 5 (run: 50 m), 10 s at 6 (high-speed: 60 m), 10 s at 8 (sprint: 80 m).
        static double X(double t) => t <= 10 ? t : t <= 20 ? 10 + 3 * (t - 10) : t <= 30 ? 40 + 5 * (t - 20) : t <= 40 ? 90 + 6 * (t - 30) : 150 + 8 * (t - 40);
        var samples = Track(501, X);
        var r = ExternalLoad.FromPositions(samples, Hz, Config);

        // The smoothing blurs each change of speed over 0.7 s, so a zone can be a metre or two out.
        Assert.InRange(r.WalkDistanceM, 9, 11);
        Assert.InRange(r.JogDistanceM, 28, 32);
        Assert.InRange(r.RunDistanceM, 48, 52);
        Assert.InRange(r.HsrDistanceM, 58, 62);
        Assert.InRange(r.SprintDistanceM, 78, 82);
        Assert.Equal(r.TotalDistanceM, r.WalkDistanceM + r.JogDistanceM + r.RunDistanceM + r.HsrDistanceM + r.SprintDistanceM, 9);

        var live = ExternalLoad.Timeline(samples, Hz, Config);
        Assert.Equal(r.WalkDistanceM, live.WalkDistanceM[^1], 9);
        Assert.Equal(r.JogDistanceM, live.JogDistanceM[^1], 9);
    }

    [Fact]
    public void A_burst_too_short_to_count_as_high_speed_running_counts_as_running()
    {
        // 5 m/s throughout except 0.3 s at 6 m/s: below the 0.5 s an effort needs, so nothing is high-speed running and nothing is lost.
        var r = ExternalLoad.FromPositions(Track(101, t => 5 * t + Math.Clamp(t - 5, 0, 0.3)), Hz, Config);
        Assert.Equal(0, r.HsrDistanceM);
        Assert.Equal(r.TotalDistanceM, r.RunDistanceM, 9);
    }

    /// <summary>Jogs at 1 m/s for 2 s, speeds up at 4 m/s² for 1.5 s to 7 m/s, holds it for 1 s, brakes at 5 m/s² for 1.2 s back to 1 m/s, jogs for 2 s.</summary>
    private static double BurstAndStop(double t)
    {
        double a = Math.Clamp(t - 2, 0, 1.5), hold = Math.Clamp(t - 3.5, 0, 1), b = Math.Clamp(t - 4.5, 0, 1.2), end = Math.Max(0, t - 5.7);
        return Math.Min(t, 2) + a + 2 * a * a + 7 * hold + 7 * b - 2.5 * b * b + end;
    }

    [Fact]
    public void A_burst_and_a_stop_become_moments_with_the_speeds_before_and_after()
    {
        var moments = ExternalLoad.Timeline(Track(78, BurstAndStop), Hz, Config).Moments;

        Assert.Equal([MomentKind.Burst, MomentKind.Stop], moments.Select(m => m.Kind));
        var (burst, stop) = (moments[0], moments[1]);
        // The speeds are read where the acceleration passes ±3 m/s². The smoothing (0.7 s) rounds the corners, so the
        // full 1 → 7 m/s shows as a little less, never more.
        Assert.InRange(burst.FromMs, 1, 2.2);
        Assert.InRange(burst.ToMs, 5.8, 7);
        Assert.InRange(burst.DurationS, 1, 1.5);
        Assert.InRange(burst.PeakIndex / Hz, 2.3, 3.2);
        Assert.InRange(stop.FromMs, 5.8, 7);
        Assert.InRange(stop.ToMs, 1, 2.2);
        Assert.InRange(stop.PeakIndex / Hz, 4.7, 5.5);
        Assert.Equal(burst.ToMs - burst.FromMs, burst.Size, 9);
        Assert.Equal(stop.FromMs - stop.ToMs, stop.Size, 9);
        Assert.InRange(burst.DistanceM, 4, 7); // about 1.3 s at a mean of 4 m/s
    }

    [Fact]
    public void A_sprint_moment_reports_its_best_second_and_its_length()
    {
        // 4 s at 4 m/s, then up by 1 m/s² for 4 s to 8 m/s, 3 s at 8 m/s, down by 1 m/s² for 4 s, 4 s at 4 m/s.
        static double X(double t)
        {
            double up = Math.Clamp(t - 4, 0, 4), hold = Math.Clamp(t - 8, 0, 3), down = Math.Clamp(t - 11, 0, 4), end = Math.Max(0, t - 15);
            return 4 * Math.Min(t, 4) + 4 * up + up * up / 2 + 8 * hold + 8 * down - down * down / 2 + 4 * end;
        }
        var sprint = Assert.Single(ExternalLoad.Timeline(Track(191, X), Hz, Config).Moments);
        Assert.Equal(MomentKind.Sprint, sprint.Kind);
        Assert.Equal(8, sprint.ToMs, 6);
        Assert.Equal(sprint.ToMs, sprint.Size);
        // Above 7 m/s from t = 7 to t = 12: 5 s, of which 1 s up (7.5 m), 3 s at 8 m/s (24 m) and 1 s down (7.5 m) = 39 m.
        // The speed is exactly 7 m/s at both ends, so rounding can add one sample (0.1 s, 0.7 m).
        Assert.InRange(sprint.DurationS, 4.8, 5.11);
        Assert.InRange(sprint.DistanceM, 37.5, 39.8);
        Assert.InRange(sprint.PeakIndex / Hz, 8.3, 10.7);
    }

    [Theory]
    // From 1 m/s for 1 s: 10.18 − 9.18 · e^(−9.94 / 10.18) = 10.18 − 9.18 · 0.3767 = 6.72 m/s is the most anyone reaches.
    [InlineData(MomentKind.Burst, 1, 6.7, 1.0, true)]
    [InlineData(MomentKind.Burst, 1, 6.8, 1.0, false)]
    // From 5 m/s for 1 s: 10.18 − 5.18 · 0.3767 = 8.23 m/s. The faster you already are, the less you can add.
    [InlineData(MomentKind.Burst, 5, 8.2, 1.0, true)]
    [InlineData(MomentKind.Burst, 5, 8.3, 1.0, false)]
    // Stops: 8 → 2 m/s in 1 s is 6.0 m/s² (possible); in 0.9 s it is 6.7 (not).
    [InlineData(MomentKind.Stop, 8, 2, 1.0, true)]
    [InlineData(MomentKind.Stop, 8, 2, 0.9, false)]
    // Sprints: the best second may reach 10.18 m/s.
    [InlineData(MomentKind.Sprint, 7, 10.1, 3.0, true)]
    [InlineData(MomentKind.Sprint, 7, 10.3, 3.0, false)]
    public void Efforts_beyond_the_cut_offs_are_taken_for_tracking_errors(MomentKind kind, double fromMs, double toMs, double durationS, bool believable) =>
        Assert.Equal(believable, ExternalLoad.IsBelievable(new Moment(kind, 0, 0, 0, fromMs, toMs, durationS, 0)));

    [Fact]
    public void A_tracking_jump_is_no_moment_and_spoils_what_is_within_a_second_of_it()
    {
        // The burst and stop from before, then the position slides 6 m in 0.6 s, 0.7 s after the stop:
        // the camera correcting itself. The burst, more than a second earlier, stays.
        var moments = ExternalLoad.Timeline(Track(100, t => BurstAndStop(t) + 9 * Math.Clamp(t - 6.4, 0, 0.6)), Hz, Config).Moments;
        Assert.Equal([MomentKind.Burst], moments.Select(m => m.Kind));
    }

    [Fact]
    public void An_effort_the_camera_did_not_see_from_start_to_end_is_counted_but_is_no_moment()
    {
        // One position in the middle of the burst (t = 2.8 s) is extrapolated.
        var samples = Track(78, BurstAndStop);
        samples[28] = samples[28] with { Estimated = true };
        var timeline = ExternalLoad.Timeline(samples, Hz, Config);
        Assert.Equal(1, timeline.Accels[^1]);
        Assert.Equal([MomentKind.Stop], timeline.Moments.Select(m => m.Kind));
    }
}
