using Redline.Analytics.External;

namespace Redline.Analytics.Tests;

/// <summary>Distance and speed from phone, watch and vest recordings, against values worked out by hand.</summary>
public class GpsRunTests
{
    private static List<LocalFix> Line(double fromS, double toS, double stepS, Func<double, double> x, double? accuracy = 5) =>
        [.. Enumerable.Range(0, (int)Math.Round((toS - fromS) / stepS) + 1).Select(i => new LocalFix(fromS + i * stepS, x(fromS + i * stepS), 0, accuracy))];

    [Fact]
    public void Latitude_and_longitude_become_metres_from_the_start()
    {
        // One thousandth of a degree north: 6 371 008.8 m × 0.001 × π/180 = 111.195 m, anywhere on Earth.
        // The same step east at 60° north is cos 60° = half of that: 55.5975 m.
        var (x, y) = GpsRun.ToMetres(60, 30, 60.001, 30.001);
        Assert.Equal(111.195, y, 3);
        Assert.Equal(55.5975, x, 3);
    }

    [Fact]
    public void A_steady_run_keeps_its_exact_length_through_the_smoothing()
    {
        // 60 s at 3 m/s, one fix a second: 180 m, all of it moving, and the fastest 5 s are also 3 m/s.
        var run = GpsRun.FromFixes(Line(0, 60, 1, t => 3 * t));
        Assert.Equal(180, run.DistanceM, 6);
        Assert.Equal(60, run.MovingS, 6);
        Assert.Equal(3, run.FastestMs!.Value, 6);
        Assert.Equal(1, run.SampleRateHz, 6);
        Assert.Equal(5, run.MedianAccuracyM);
        Assert.False(run.SprintsAreReliable);
        Assert.All(run.Path, p => Assert.Equal(3, p.SpeedMs, 6));
    }

    [Fact]
    public void A_vest_s_missing_readings_are_filled_only_when_the_gap_is_short()
    {
        // 10 readings a second at 5 m/s: 0.5 m between readings. The one at 0.3 s is missing (a gap of 0.2 s: filled, at
        // 1.5 m), and so are the ones from 1.1 to 1.6 s (a gap of 0.7 s: left empty).
        var fixes = Line(0, 2, 0.1, t => 5 * t, null).Where((_, i) => i != 3 && i is < 11 or > 16).ToList();
        var samples = GpsRun.OnEvenClock(fixes, 10);

        Assert.Equal(21, samples.Count);
        Assert.Equal(1.5, samples[3].XM!.Value, 9);
        Assert.True(samples[3].Estimated); // adds distance, never top speed
        Assert.All(samples.Where((_, i) => i != 3), s => Assert.False(s.Estimated));
        Assert.Equal([11, 12, 13, 14, 15, 16], samples.Select((s, i) => (s, i)).Where(s => s.s.XM is null).Select(s => s.i));
        Assert.Equal(10, samples[20].XM!.Value, 9);
    }

    [Fact]
    public void A_vest_whose_clock_drifts_is_read_at_even_moments()
    {
        // Readings at 0, 0.11, 0.19, 0.3 s at 10 m/s. At exactly 0.1 s the position is between the first two:
        // 0 + 1.1 × (0.1 / 0.11) = 1.0 m; at 0.2 s it is 1.9 + 1.1 × (0.01 / 0.11) = 2.0 m.
        List<LocalFix> fixes = [new(0, 0, 0, null), new(0.11, 1.1, 0, null), new(0.19, 1.9, 0, null), new(0.3, 3, 0, null)];
        var samples = GpsRun.OnEvenClock(fixes, 10);
        Assert.Equal([0, 1, 2, 3], samples.Select(s => Math.Round(s.XM!.Value, 9)));
        Assert.All(samples, s => Assert.False(s.Estimated));
        Assert.Empty(GpsRun.OnEvenClock([], 10));
    }

    [Theory]
    [InlineData(18, RecordingGrade.Good)]  // 18 of 3,600 readings missing = 0.5%
    [InlineData(54, RecordingGrade.Fair)]  // 54 of 3,600 = 1.5%
    [InlineData(342, RecordingGrade.Fair)] // 342 of 3,600 = 9.5%
    [InlineData(396, RecordingGrade.Poor)] // 396 of 3,600 = 11%
    public void Missing_readings_lower_the_grade_even_when_the_gaps_are_short_enough_to_bridge(int missing, RecordingGrade expected)
    {
        // One hour, a reading a second, with every fifth one missing until enough are gone.
        var fixes = Line(0, 3600, 1, t => t).Where((_, i) => i % 5 != 1 || i / 5 >= missing).ToList();
        Assert.Equal(3601 - missing, fixes.Count);
        var coverage = RecordingQuality.Of(fixes, 1);
        Assert.Equal((60, 0), (coverage.SessionMin, coverage.BreakMin));
        Assert.Equal(missing / 3600.0, coverage.LostShare, 6);
        Assert.Equal(expected, coverage.Grade);
    }

    [Fact]
    public void A_long_gap_is_not_called_lost_but_never_passes_as_complete()
    {
        // Two halves of 30 minutes with 15 minutes between them. Half-time or a lost signal? The file can't tell, so: Fair.
        var coverage = RecordingQuality.Of([.. Line(0, 1800, 1, t => t), .. Line(2700, 4500, 1, t => t)], 1);
        Assert.Equal(60, coverage.SessionMin, 6);
        Assert.Equal(15, coverage.BreakMin, 6);
        Assert.Equal(0, coverage.LostShare, 6);
        Assert.Equal(RecordingGrade.Fair, coverage.Grade);
    }

    [Fact]
    public void A_vest_lying_still_covers_no_ground()
    {
        // Ten seconds drifting at 0.2 m/s: 2 m that nobody ran. With the 0.5 m/s cut-off it is 0; at 3 m/s all 30 m count.
        List<PositionSample> Moving(double speedMs) => [.. Enumerable.Range(0, 101).Select(i => new PositionSample(i / 10.0, speedMs * i / 10, 0))];
        double Distance(double speedMs, double standingMs) => ExternalLoad.FromPositions(Moving(speedMs), 10, AnalyticsConfig.Default, standingSpeedMs: standingMs).TotalDistanceM;
        Assert.Equal(2, Distance(0.2, 0), 6);
        Assert.Equal(0, Distance(0.2, AnalyticsDefaults.GpsStandingSpeedMs), 6);
        Assert.Equal(30, Distance(3, AnalyticsDefaults.GpsStandingSpeedMs), 6);
    }

    [Fact]
    public void The_fastest_five_seconds_are_a_mean_over_five_seconds()
    {
        // 20 s at 2 m/s, 9 s at 6 m/s, 20 s at 2 m/s. Smoothing only touches fixes within 2 s of a change of pace, so the
        // middle 5 s of the fast part (22 s to 27 s) stay at exactly 6 m/s.
        var run = GpsRun.FromFixes(Line(0, 49, 1, t => t <= 20 ? 2 * t : t <= 29 ? 40 + 6 * (t - 20) : 94 + 2 * (t - 29)));
        Assert.Equal(6, run.FastestMs!.Value, 6);
        Assert.Equal(22, run.FastestStartS!.Value, 6);
    }

    [Fact]
    public void A_live_run_gives_the_same_numbers_as_the_finished_recording_after_every_single_fix()
    {
        // A wandering 15-minute run with everything that happens to a phone: uneven gaps, stops, pauses over 10 s, fixes
        // that are too inaccurate, out of order or impossibly far away. After each fix the two must agree.
        var random = new Random(2026);
        var all = new List<LocalFix>();
        var live = new LiveRun();
        double t = 0, x = 0, y = 0;
        for (int i = 0; i < 900; i++)
        {
            t += random.Next(100) switch { < 2 => 14, < 6 => -0.5, < 40 => 0.4, _ => 1 };
            double pace = (i / 60) % 4 == 3 ? 0.1 : 1 + 6 * random.NextDouble();
            x += pace * Math.Cos(i / 40.0);
            y += pace * Math.Sin(i / 40.0);
            double jump = random.Next(50) == 0 ? 400 : 0;
            var fix = new LocalFix(t, x + jump, y, random.Next(30) == 0 ? 60 : 5);
            all.Add(fix);
            live.Add(fix);

            var whole = GpsRun.FromFixes(all);
            var now = live.Now();
            if (whole.Path.Count == 0)
            {
                continue;
            }
            Assert.Equal(whole.Path[^1].X, now.X, 6);
            Assert.Equal(whole.Path[^1].Y, now.Y, 6);
            Assert.Equal(whole.DistanceM, now.DistanceM, 6);
            Assert.Equal(whole.DurationS, now.DurationS, 6);
            Assert.Equal(whole.FastestMs ?? -1, now.FastestMs ?? -1, 6);
            Assert.Equal(whole.Path.Count < 3 ? -1 : whole.Path.TakeLast(3).Average(p => p.SpeedMs), now.SpeedMs ?? -1, 6);
            Assert.InRange(live.RememberedFixes, 1, 12); // about four seconds of positions, never the route
        }
        Assert.True(GpsRun.FromFixes(all).DroppedFixes > 20 && live.Now().DistanceM > 1000, "the made-up run should have had some of everything");
    }

    /// <summary>30 s at 3 m/s, 3 s at 8 m/s, 30 s at 3 m/s: 90 + 24 + 90 = 204 m.</summary>
    private static double JogSprintJog(double t) => t <= 30 ? 3 * t : t <= 33 ? 90 + 8 * (t - 30) : 114 + 3 * (t - 33);

    [Fact]
    public void A_three_second_sprint_from_a_vest_is_still_a_sprint()
    {
        // 8 m/s is above the 7 m/s sprint line and 3 s is longer than its minimum. The match engine smooths the cleaned
        // fixes once over 0.7 s, so the sprint survives.
        var run = GpsRun.FromFixes(Line(0, 63, 0.1, JogSprintJog));
        var load = ExternalLoad.FromPositions([.. run.Cleaned.Select(f => new PositionSample(f.TimeS, f.X, f.Y))], run.SampleRateHz, AnalyticsConfig.Default);
        Assert.Equal(1, load.SprintEfforts);
        Assert.Equal(204, load.TotalDistanceM, 0);
        Assert.Equal(204, run.DistanceM, 3);
        // Fastest 5 s: 3 s × 8 + 2 s × 3 = 30 m in 5 s = 6 m/s.
        Assert.Equal(6, run.FastestMs!.Value, 1);
    }

    [Fact]
    public void Once_a_second_a_short_burst_reads_slow_as_the_app_says()
    {
        // 30 s at 3 m/s, 5 s at 8 m/s, 30 s at 3 m/s, one fix a second. Averaging five fixes makes each second's speed the
        // mean of five: 8 in the middle, then 7, then 6 at the edges.
        // Over the 5 s that is (8 + 7×2 + 6×2) / 5 = 6.8 m/s.
        var run = GpsRun.FromFixes(Line(0, 65, 1, t => t <= 30 ? 3 * t : t <= 35 ? 90 + 8 * (t - 30) : 130 + 3 * (t - 35)));
        Assert.Equal(6.8, run.FastestMs!.Value, 6);
        Assert.False(run.SprintsAreReliable);
    }

    [Fact]
    public void A_vest_keeps_the_length_of_tight_turns()
    {
        // A circle of 3 m radius at 3 m/s for 120 s: 360 m. Smoothing over ±0.35 s shortens it by about 1.5%.
        var fixes = Enumerable.Range(0, 1201).Select(i => new LocalFix(i * 0.1, 3 * Math.Cos(i * 0.1), 3 * Math.Sin(i * 0.1), null)).ToList();
        Assert.InRange(GpsRun.FromFixes(fixes).DistanceM, 352, 360);
    }

    [Fact]
    public void Standing_still_adds_no_distance_and_a_pause_is_not_bridged()
    {
        // Standing: the phone wanders 0.2 m a second. 0.2 m/s is under the 0.5 m/s cut, so 0 m.
        Assert.Equal(0, GpsRun.FromFixes(Line(0, 60, 1, t => 0.2 * t)).DistanceM);

        // 10 s at 3 m/s, a 60 s pause 200 m further on, 10 s at 3 m/s: 30 + 30 = 60 m. The 200 m in between don't count.
        var run = GpsRun.FromFixes([.. Line(0, 10, 1, t => 3 * t), .. Line(70, 80, 1, t => 230 + 3 * (t - 70))]);
        Assert.Equal(60, run.DistanceM, 6);
        Assert.Equal(20, run.DurationS, 6);
        Assert.Equal(2, run.Path.Count(p => p.StartsSegment));
    }

    [Fact]
    public void Inaccurate_impossible_and_out_of_order_fixes_are_left_out()
    {
        var fixes = Line(0, 20, 1, t => 3 * t);
        fixes[5] = fixes[5] with { X = 500 };            // 485 m in one second
        fixes[8] = fixes[8] with { AccuracyM = 80 };     // the phone itself says ±80 m
        fixes[12] = fixes[12] with { TimeS = 3 };        // back in time
        var run = GpsRun.FromFixes(fixes);
        Assert.Equal((18, 3), (run.UsedFixes, run.DroppedFixes));
        Assert.Equal(60, run.DistanceM, 6);              // the straight line across each single gap is still 3 m/s
    }

    [Fact]
    public void Ten_readings_a_second_are_enough_for_sprints_and_short_recordings_have_no_top_speed()
    {
        Assert.True(GpsRun.FromFixes(Line(0, 10, 0.1, t => 7 * t)).SprintsAreReliable);
        Assert.Null(GpsRun.FromFixes(Line(0, 4, 1, t => 3 * t)).FastestMs);
        var nothing = GpsRun.FromFixes([]);
        Assert.Equal((0d, 0d, 0), (nothing.DistanceM, nothing.SampleRateHz, nothing.UsedFixes));
    }

    [Fact]
    public void A_run_is_split_by_speed_and_the_zones_add_up_to_its_distance()
    {
        // One fix a second along a line: 60 s at 0.2 m/s (GPS wander, counts nowhere), 60 s at 1.5 (walk: 90 m), 60 s at 3 (jog: 180 m),
        // 60 s at 5 (run: 300 m), 60 s at 6 (above 5.5 m/s, fast: 360 m).
        double[] speeds = [0.2, 1.5, 3, 5, 6];
        var fixes = new List<LocalFix> { new(0, 0, 0, null) };
        for (int s = 0; s < 300; s++)
        {
            fixes.Add(new LocalFix(s + 1, fixes[^1].X + speeds[s / 60], 0, null));
        }
        var run = GpsRun.FromFixes(fixes);
        var zones = GpsRun.Zones(run.Path, AnalyticsDefaults.HsrThresholdMs);

        // Smoothing over ±2 s blurs each change of speed a little.
        Assert.InRange(zones.WalkM, 85, 95);
        Assert.InRange(zones.JogM, 173, 187);
        Assert.InRange(zones.RunM, 288, 312);
        Assert.InRange(zones.FastM, 348, 366);
        Assert.Equal(run.DistanceM, zones.WalkM + zones.JogM + zones.RunM + zones.FastM, 6);
    }
}
