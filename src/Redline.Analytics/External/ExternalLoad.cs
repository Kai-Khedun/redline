namespace Redline.Analytics.External;

/// <summary>One tracking sample for one player. Null coordinates = not tracked (e.g. off camera).</summary>
/// <param name="TimeS">Time since the start of the session (s).</param>
/// <param name="XM">x position (m), or null.</param>
/// <param name="YM">y position (m), or null.</param>
public sealed record PositionSample(double TimeS, double? XM, double? YM);

/// <summary>External load computed from positions.</summary>
/// <param name="TotalDistanceM">Distance covered while tracked (m).</param>
/// <param name="HsrDistanceM">Distance in HSR efforts, sprint distance excluded (the 19.8–25.2 km/h band by default).</param>
/// <param name="SprintDistanceM">Distance in sprint efforts (&gt; 25.2 km/h by default, ≥ 1 s).</param>
/// <param name="HsrEfforts">HSR efforts (≥ 0.5 s above the HSR threshold).</param>
/// <param name="SprintEfforts">Sprint efforts (≥ 1 s above the sprint threshold).</param>
/// <param name="Accels">High-intensity accelerations (≥ 0.5 s above +3 m/s²).</param>
/// <param name="Decels">High-intensity decelerations (≥ 0.5 s below −3 m/s²).</param>
/// <param name="MaxSpeedMs">Peak smoothed speed (m/s).</param>
/// <param name="MaxSpeedPctOfMss">Peak speed as % of the athlete's maximal sprint speed, if known.</param>
/// <param name="DurationMin">Session duration (first to last sample).</param>
/// <param name="MetresPerMinute">Total distance / duration.</param>
/// <param name="RejectedSamples">Samples rejected as tracking errors (implied speed &gt; 12 m/s).</param>
/// <param name="UntrackedSeconds">Time with no usable position (missing, rejected or too-short segments).</param>
/// <param name="SampleRateHz">Sample rate used.</param>
public sealed record ExternalLoadResult(
    double TotalDistanceM,
    double HsrDistanceM,
    double SprintDistanceM,
    int HsrEfforts,
    int SprintEfforts,
    int Accels,
    int Decels,
    double MaxSpeedMs,
    double? MaxSpeedPctOfMss,
    double DurationMin,
    double MetresPerMinute,
    int RejectedSamples,
    double UntrackedSeconds,
    double SampleRateHz);

/// <summary>
/// External load from x/y positions (research notes §5; brief §5.7). PlayerLoad is accelerometer-only (100 Hz IMU)
/// and is deliberately NOT computed here.
/// </summary>
public static class ExternalLoad
{
    /// <summary>Savitzky–Golay window: 7 samples (0.7 s at 10 Hz).</summary>
    public const int WindowSamples = 7;

    /// <summary>
    /// First-derivative Savitzky–Golay weights for a 7-point quadratic fit: (−3, −2, −1, 0, 1, 2, 3) / 28 per sample.
    /// Differentiating the fitted parabola instead of raw positions is what "smooth before differentiating" means.
    /// </summary>
    private static readonly double[] DerivativeWeights = [-3 / 28.0, -2 / 28.0, -1 / 28.0, 0, 1 / 28.0, 2 / 28.0, 3 / 28.0];

    /// <summary>
    /// 1. Reject tracking errors: a sample implying &gt; 12 m/s from the last good sample is dropped.
    /// 2. Split into continuous segments (a gap or rejection ends a segment; segments shorter than 7 samples are ignored).
    /// 3. Velocity = Savitzky–Golay derivative of x and y; speed = √(vx² + vy²); acceleration = SG derivative of speed.
    /// 4. Distance = Σ speed × Δt. Efforts = runs above a threshold that last at least the minimum dwell.
    ///    HSR distance = distance in HSR efforts − distance in sprint efforts (so HSR + sprint = all distance above 19.8 km/h).
    /// </summary>
    /// <param name="samples">One player's samples in time order, at a fixed rate.</param>
    /// <param name="sampleRateHz">Sample rate (10 Hz for SkillCorner, 25 Hz for Metrica).</param>
    /// <param name="config">Speed, accel and dwell thresholds.</param>
    /// <param name="maxSprintSpeedMs">The athlete's maximal sprint speed, for % MSS (optional).</param>
    public static ExternalLoadResult FromPositions(IReadOnlyList<PositionSample> samples, double sampleRateHz, AnalyticsConfig config, double? maxSprintSpeedMs = null)
    {
        if (sampleRateHz <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRateHz), sampleRateHz, "Sample rate must be positive.");
        }
        double dt = 1.0 / sampleRateHz;
        var (segments, rejected) = CleanSegments(samples, dt, config.MaxPlausibleSpeedMs);

        double distance = 0, hsrRunDistance = 0, sprintDistance = 0, maxSpeed = 0;
        int hsrEfforts = 0, sprintEfforts = 0, accels = 0, decels = 0;
        int usedSamples = 0;

        foreach (var segment in segments)
        {
            double[] speed = SpeedSeries(segment, dt);
            double[] accel = Derivative(speed, dt);
            usedSamples += segment.Count;

            // Each sample except the last stands for the interval to the next sample.
            int intervals = speed.Length - 1;
            for (int i = 0; i < intervals; i++)
            {
                distance += speed[i] * dt;
            }
            maxSpeed = Math.Max(maxSpeed, speed.Max());

            var hsr = Efforts(speed, intervals, i => speed[i] > config.HsrThresholdMs, config.HsrMinDwellS, dt);
            hsrEfforts += hsr.Count;
            hsrRunDistance += hsr.Sum(run => RunDistance(speed, run, dt));

            var sprint = Efforts(speed, intervals, i => speed[i] > config.SprintThresholdMs, config.SprintMinDwellS, dt);
            sprintEfforts += sprint.Count;
            sprintDistance += sprint.Sum(run => RunDistance(speed, run, dt));

            accels += Efforts(accel, intervals, i => accel[i] > config.AccelThresholdMs2, config.AccelMinDurationS, dt).Count;
            decels += Efforts(accel, intervals, i => accel[i] < config.DecelThresholdMs2, config.AccelMinDurationS, dt).Count;
        }

        double durationS = samples.Count > 1 ? samples[^1].TimeS - samples[0].TimeS : 0;
        double durationMin = durationS / 60;
        double untrackedS = Math.Max(0, (samples.Count - usedSamples) * dt);
        return new ExternalLoadResult(
            TotalDistanceM: distance,
            HsrDistanceM: Math.Max(0, hsrRunDistance - sprintDistance),
            SprintDistanceM: sprintDistance,
            HsrEfforts: hsrEfforts,
            SprintEfforts: sprintEfforts,
            Accels: accels,
            Decels: decels,
            MaxSpeedMs: maxSpeed,
            MaxSpeedPctOfMss: maxSprintSpeedMs is > 0 ? maxSpeed / maxSprintSpeedMs.Value * 100 : null,
            DurationMin: durationMin,
            MetresPerMinute: durationMin > 0 ? distance / durationMin : 0,
            RejectedSamples: rejected,
            UntrackedSeconds: untrackedS,
            SampleRateHz: sampleRateHz);
    }

    /// <summary>Drops impossible jumps and splits the samples into continuous segments of at least 7 samples.</summary>
    private static (List<List<PositionSample>> Segments, int Rejected) CleanSegments(IReadOnlyList<PositionSample> samples, double dt, double maxSpeedMs)
    {
        var segments = new List<List<PositionSample>>();
        var current = new List<PositionSample>();
        int rejected = 0;
        PositionSample? lastGood = null;

        void Close()
        {
            if (current.Count >= WindowSamples)
            {
                segments.Add(current);
            }
            current = [];
        }

        foreach (var sample in samples)
        {
            if (sample.XM is null || sample.YM is null)
            {
                Close();
                lastGood = null;
                continue;
            }
            if (lastGood is not null)
            {
                double elapsed = sample.TimeS - lastGood.TimeS;
                double step = Math.Sqrt(Math.Pow(sample.XM.Value - lastGood.XM!.Value, 2) + Math.Pow(sample.YM.Value - lastGood.YM!.Value, 2));
                if (elapsed > 0 && step / elapsed > maxSpeedMs)
                {
                    rejected++;
                    Close(); // the gap left by the rejected sample ends the segment
                    continue;
                }
                if (elapsed > 1.5 * dt)
                {
                    Close();
                }
            }
            current.Add(sample);
            lastGood = sample;
        }
        Close();
        return (segments, rejected);
    }

    /// <summary>Speed (m/s) at each sample from the SG derivative of x and y.</summary>
    private static double[] SpeedSeries(List<PositionSample> segment, double dt)
    {
        double[] vx = Derivative([.. segment.Select(s => s.XM!.Value)], dt);
        double[] vy = Derivative([.. segment.Select(s => s.YM!.Value)], dt);
        return [.. vx.Zip(vy, (x, y) => Math.Sqrt(x * x + y * y))];
    }

    /// <summary>7-point Savitzky–Golay first derivative; the 3 samples at each edge copy the nearest full-window value.</summary>
    private static double[] Derivative(double[] values, double dt)
    {
        int half = WindowSamples / 2;
        var result = new double[values.Length];
        for (int i = half; i < values.Length - half; i++)
        {
            double sum = 0;
            for (int k = -half; k <= half; k++)
            {
                sum += DerivativeWeights[k + half] * values[i + k];
            }
            result[i] = sum / dt;
        }
        for (int i = 0; i < half; i++)
        {
            result[i] = result[half];
            result[values.Length - 1 - i] = result[values.Length - 1 - half];
        }
        return result;
    }

    /// <summary>Runs of consecutive intervals where <paramref name="above"/> holds and that last ≥ <paramref name="minDurationS"/>.</summary>
    internal static List<(int Start, int Length)> Efforts(double[] series, int intervals, Func<int, bool> above, double minDurationS, double dt)
    {
        var runs = new List<(int Start, int Length)>();
        int start = -1;
        for (int i = 0; i <= intervals; i++)
        {
            bool inRun = i < intervals && above(i);
            if (inRun && start < 0)
            {
                start = i;
            }
            else if (!inRun && start >= 0)
            {
                int length = i - start;
                if (length * dt >= minDurationS - 1e-9)
                {
                    runs.Add((start, length));
                }
                start = -1;
            }
        }
        return runs;
    }

    private static double RunDistance(double[] speed, (int Start, int Length) run, double dt)
    {
        double sum = 0;
        for (int i = run.Start; i < run.Start + run.Length; i++)
        {
            sum += speed[i] * dt;
        }
        return sum;
    }
}
