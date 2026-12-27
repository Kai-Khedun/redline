namespace Redline.Analytics.External;

/// <summary>One tracking sample for one player. Null coordinates = not tracked.</summary>
/// <param name="TimeS">Time since the start of the session (s).</param>
/// <param name="XM">x position (m), or null.</param>
/// <param name="YM">y position (m), or null.</param>
/// <param name="Estimated">
/// True when the source estimated the position instead of seeing it (broadcast tracking extrapolates off-camera players).
/// Estimated positions count towards distance (reported separately) but never towards peak speed: a speed only counts as
/// camera-seen when every position in its smoothing window was seen and it isn't at the edge of a tracked stretch.
/// </param>
public sealed record PositionSample(double TimeS, double? XM, double? YM, bool Estimated = false);

/// <summary>External load computed from positions.</summary>
/// <param name="TotalDistanceM">Distance covered while tracked (m).</param>
/// <param name="HsrDistanceM">Distance in HSR efforts, sprint distance excluded (the 19.8–25.2 km/h band by default).</param>
/// <param name="SprintDistanceM">Distance in sprint efforts (&gt; 25.2 km/h by default, ≥ 1 s).</param>
/// <param name="HsrEfforts">HSR efforts (≥ 0.5 s above the HSR threshold).</param>
/// <param name="SprintEfforts">Sprint efforts (≥ 1 s above the sprint threshold).</param>
/// <param name="Accels">High-intensity accelerations (≥ 0.5 s above +3 m/s²).</param>
/// <param name="Decels">High-intensity decelerations (≥ 0.5 s below −3 m/s²).</param>
/// <param name="MaxSpeedMs">
/// Peak speed (m/s): the highest mean of the smoothed speed over 1 s of positions the camera saw
/// (<see cref="AnalyticsDefaults.PeakSpeedWindowS"/>). Null when there is no such second ("not seen by the camera").
/// </param>
/// <param name="MaxSpeedPctOfMss">Peak speed as % of the athlete's maximal sprint speed, if known.</param>
/// <param name="DurationMin">Session duration (first to last sample).</param>
/// <param name="MetresPerMinute">Total distance / tracked minutes (the time the distance was measured over).</param>
/// <param name="RejectedSamples">Samples rejected as tracking errors (implied speed &gt; 12 m/s).</param>
/// <param name="UntrackedSeconds">Time with no usable position (missing, rejected or too-short segments).</param>
/// <param name="SampleRateHz">Sample rate used.</param>
/// <param name="TrackedMinutes">Time inside usable segments (min): the time the distance was measured over.</param>
/// <param name="EstimatedDistanceM">Part of the distance from intervals with an estimated (off-camera) end point (m).</param>
/// <param name="WalkDistanceM">Distance at up to 7.2 km/h, standing included (<see cref="AnalyticsDefaults.WalkMaxSpeedMs"/>).</param>
/// <param name="JogDistanceM">Distance at 7.2–14.4 km/h (<see cref="AnalyticsDefaults.JogMaxSpeedMs"/>).</param>
public sealed record ExternalLoadResult(
    double TotalDistanceM,
    double HsrDistanceM,
    double SprintDistanceM,
    int HsrEfforts,
    int SprintEfforts,
    int Accels,
    int Decels,
    double? MaxSpeedMs,
    double? MaxSpeedPctOfMss,
    double DurationMin,
    double MetresPerMinute,
    int RejectedSamples,
    double UntrackedSeconds,
    double SampleRateHz,
    double TrackedMinutes,
    double EstimatedDistanceM,
    double WalkDistanceM,
    double JogDistanceM)
{
    /// <summary>
    /// Distance between jogging and high-speed running (14.4–19.8 km/h): what is left of the total. Bursts above
    /// 19.8 km/h that were too short to count as an effort are in here too, so the five zones always add up to the total.
    /// </summary>
    public double RunDistanceM => Math.Max(0, TotalDistanceM - WalkDistanceM - JogDistanceM - HsrDistanceM - SprintDistanceM);
}

/// <summary>
/// Running totals at every input sample, for live meters during a replay (brief §4.3). Index i holds the totals that are
/// known once sample i has been seen. An effort only counts once it has lasted its minimum duration, so the band
/// distances (HSR, sprint) run up to <see cref="DecisionLagS"/> behind the picture. At the end of each tracked segment
/// everything is settled, so the last values equal <see cref="ExternalLoad.FromPositions"/> exactly.
/// </summary>
/// <param name="SpeedMs">Smoothed speed at each sample (m/s), or null when the sample is not in a usable segment.</param>
/// <param name="DistanceM">Running total distance (m).</param>
/// <param name="HsrDistanceM">Running HSR-band distance (m), sprint excluded.</param>
/// <param name="SprintDistanceM">Running sprint distance (m).</param>
/// <param name="HsrEfforts">Running count of HSR efforts.</param>
/// <param name="SprintEfforts">Running count of sprint efforts.</param>
/// <param name="Accels">Running count of high-intensity accelerations.</param>
/// <param name="Decels">Running count of high-intensity decelerations.</param>
/// <param name="MaxSpeedMs">Running peak speed (m/s) as in <see cref="ExternalLoadResult.MaxSpeedMs"/>; null until the camera has seen a full window.</param>
/// <param name="EstimatedDistanceM">Running distance from intervals with an estimated end point (m).</param>
/// <param name="DecisionLagS">How far the band distances can trail the picture (s): the longest minimum dwell.</param>
/// <param name="SpeedSeen">
/// Whether each sample's speed rests only on camera-seen positions: every position in its smoothing window was seen,
/// and it is not within half a window of a segment edge (where the smoothed speed is copied, not measured).
/// </param>
/// <param name="WalkDistanceM">Running distance at up to 7.2 km/h (m).</param>
/// <param name="JogDistanceM">Running distance at 7.2–14.4 km/h (m).</param>
/// <param name="Moments">Every hard acceleration, hard stop and sprint the camera saw and a footballer could really make, in time order.</param>
public sealed record ExternalLoadTimeline(
    double?[] SpeedMs,
    double[] DistanceM,
    double[] HsrDistanceM,
    double[] SprintDistanceM,
    int[] HsrEfforts,
    int[] SprintEfforts,
    int[] Accels,
    int[] Decels,
    double?[] MaxSpeedMs,
    double DecisionLagS,
    double[] EstimatedDistanceM,
    bool[] SpeedSeen,
    double[] WalkDistanceM,
    double[] JogDistanceM,
    IReadOnlyList<Moment> Moments);

/// <summary>What a <see cref="Moment"/> is.</summary>
public enum MomentKind
{
    /// <summary>A high-intensity acceleration (≥ 0.5 s above +3 m/s²).</summary>
    Burst,
    /// <summary>A high-intensity deceleration (≥ 0.5 s below −3 m/s²).</summary>
    Stop,
    /// <summary>A sprint (≥ 1 s above 25.2 km/h).</summary>
    Sprint,
}

/// <summary>
/// One hard acceleration, hard stop or sprint. The efforts are the same ones the meters count, but only those the camera
/// saw, with a second to spare, and that don't look like a tracking error (<see cref="ExternalLoad.IsBelievable"/>). Positions can't show a collision (that takes the motion sensor in a vest), so there is none here.
/// </summary>
/// <param name="Kind">Burst, stop or sprint.</param>
/// <param name="StartIndex">Input sample where it starts.</param>
/// <param name="PeakIndex">Where it was hardest: the largest acceleration or braking, or the middle of a sprint's fastest second.</param>
/// <param name="EndIndex">Input sample where it ends.</param>
/// <param name="FromMs">Speed at the start (m/s).</param>
/// <param name="ToMs">Speed at the end (m/s); for a sprint its top speed, the best mean over 1 s.</param>
/// <param name="DurationS">How long it lasted (s): for a burst or a stop, the time beyond ±3 m/s².</param>
/// <param name="DistanceM">Distance covered in that time (m).</param>
public sealed record Moment(MomentKind Kind, int StartIndex, int PeakIndex, int EndIndex, double FromMs, double ToMs, double DurationS, double DistanceM)
{
    /// <summary>
    /// How big it was, to rank moments of one kind: the change in speed (m/s) for a burst or a stop, the top speed for a
    /// sprint. The change in speed is used instead of the peak acceleration because one noisy position moves a peak much
    /// more than it moves the speed before and after.
    /// </summary>
    public double Size => Kind == MomentKind.Sprint ? ToMs : Math.Abs(ToMs - FromMs);
}

/// <summary>
/// External load from x/y positions (research notes §5; brief §5.7). PlayerLoad is accelerometer-only (100 Hz IMU)
/// and is deliberately NOT computed here.
/// </summary>
public static class ExternalLoad
{
    /// <summary>The Savitzky–Golay window can't be shorter than 3 samples (one each side of the centre).</summary>
    private const int MinWindowSamples = 3;

    /// <summary>
    /// 1. Reject tracking errors: a sample implying &gt; 12 m/s from the last good sample is dropped. A single bad sample
    ///    between two good ones is bridged by a straight line so one glitch doesn't cut a sprint in two; a bad sample
    ///    followed by more bad ones is a real jump (e.g. an identity swap), so the segment ends and a new one starts.
    /// 2. Split into continuous segments (a gap or a jump ends a segment; segments shorter than the window are ignored).
    /// 3. Velocity = Savitzky–Golay derivative of x and y; speed = √(vx² + vy²); acceleration = SG derivative of speed.
    /// 4. Distance = Σ speed × Δt. Efforts = runs above a threshold that last at least the minimum dwell.
    ///    HSR distance = distance in HSR efforts − distance in sprint efforts (so HSR + sprint = all distance above 19.8 km/h).
    /// 5. Peak speed = the highest mean speed over 1 s of camera-seen speeds (see <see cref="ExternalLoadTimeline.SpeedSeen"/>).
    ///    On real broadcast tracking, extrapolated off-camera runs, re-acquisition snaps and the last frames before a
    ///    cut-away read 35–39 km/h; camera-seen seconds stay at 30–34.
    /// </summary>
    /// <param name="samples">One player's samples in time order, at a fixed rate.</param>
    /// <param name="sampleRateHz">Sample rate (10 Hz for SkillCorner, 25 Hz for Metrica).</param>
    /// <param name="config">Speed, accel, dwell and smoothing settings.</param>
    /// <param name="maxSprintSpeedMs">The athlete's maximal sprint speed, for % MSS (optional).</param>
    /// <param name="standingSpeedMs">Slower than this (m/s) adds no distance. For GPS, which wanders while a player stands still; 0 for cameras.</param>
    public static ExternalLoadResult FromPositions(IReadOnlyList<PositionSample> samples, double sampleRateHz, AnalyticsConfig config, double? maxSprintSpeedMs = null, double standingSpeedMs = 0)
    {
        var analysis = Analyse(samples, sampleRateHz, config);
        double dt = analysis.Dt;

        double distance = 0, estimatedDistance = 0, walkDistance = 0, jogDistance = 0, hsrRunDistance = 0, sprintDistance = 0, trackedS = 0;
        double jogMaxMs = Math.Min(AnalyticsDefaults.JogMaxSpeedMs, config.HsrThresholdMs);
        double? maxSpeed = null;
        int hsrEfforts = 0, sprintEfforts = 0, accels = 0, decels = 0, usedSamples = 0;
        foreach (var segment in analysis.Segments)
        {
            usedSamples += segment.Speed.Length;
            trackedS += (segment.Speed.Length - 1) * dt;
            for (int i = 0; i < segment.Speed.Length - 1; i++)
            {
                if (segment.Speed[i] < standingSpeedMs)
                {
                    continue;
                }
                distance += segment.Speed[i] * dt; // each sample except the last stands for the interval to the next
                if (segment.Speed[i] <= AnalyticsDefaults.WalkMaxSpeedMs)
                {
                    walkDistance += segment.Speed[i] * dt;
                }
                else if (segment.Speed[i] <= jogMaxMs)
                {
                    jogDistance += segment.Speed[i] * dt;
                }
                if (segment.Estimated[i] || segment.Estimated[i + 1])
                {
                    estimatedDistance += segment.Speed[i] * dt;
                }
            }
            foreach (double peak in segment.PeakSpeed.Where(v => !double.IsNaN(v)))
            {
                maxSpeed = Math.Max(maxSpeed ?? 0, peak);
            }
            hsrEfforts += segment.Hsr.Count;
            hsrRunDistance += segment.Hsr.Sum(run => RunDistance(segment.Speed, run, dt));
            sprintEfforts += segment.Sprint.Count;
            sprintDistance += segment.Sprint.Sum(run => RunDistance(segment.Speed, run, dt));
            accels += segment.Accels.Count;
            decels += segment.Decels.Count;
        }

        double durationMin = samples.Count > 1 ? (samples[^1].TimeS - samples[0].TimeS) / 60 : 0;
        double trackedMin = trackedS / 60;
        return new ExternalLoadResult(
            TotalDistanceM: distance,
            HsrDistanceM: Math.Max(0, hsrRunDistance - sprintDistance),
            SprintDistanceM: sprintDistance,
            HsrEfforts: hsrEfforts,
            SprintEfforts: sprintEfforts,
            Accels: accels,
            Decels: decels,
            MaxSpeedMs: maxSpeed,
            MaxSpeedPctOfMss: maxSpeed is { } peakMs && maxSprintSpeedMs is > 0 ? peakMs / maxSprintSpeedMs.Value * 100 : null,
            DurationMin: durationMin,
            MetresPerMinute: trackedMin > 0 ? distance / trackedMin : 0,
            RejectedSamples: analysis.Rejected,
            UntrackedSeconds: Math.Max(0, (samples.Count - usedSamples) * dt),
            SampleRateHz: sampleRateHz,
            TrackedMinutes: trackedMin,
            EstimatedDistanceM: estimatedDistance,
            WalkDistanceM: walkDistance,
            JogDistanceM: jogDistance);
    }

    /// <summary>
    /// The same analysis as <see cref="FromPositions"/>, as running totals per sample (see <see cref="ExternalLoadTimeline"/>).
    /// Distance for the interval from sample i to i + 1 is added at sample i + 1. Its HSR/sprint share is added at sample
    /// i + 1 + L, where L = the longest minimum dwell in samples, because only then is it known whether the run it belongs
    /// to lasted long enough (or at the end of its segment, if sooner). An effort is counted at the sample where it reaches
    /// its minimum dwell.
    /// </summary>
    public static ExternalLoadTimeline Timeline(IReadOnlyList<PositionSample> samples, double sampleRateHz, AnalyticsConfig config)
    {
        var analysis = Analyse(samples, sampleRateHz, config);
        double dt = analysis.Dt;
        int n = samples.Count;
        int lag = SamplesFor(Math.Max(config.HsrMinDwellS, config.SprintMinDwellS), dt);
        int hsrNeed = SamplesFor(config.HsrMinDwellS, dt);
        int sprintNeed = SamplesFor(config.SprintMinDwellS, dt);
        int accelNeed = SamplesFor(config.AccelMinDurationS, dt);

        var speed = new double?[n];
        var seen = new bool[n];
        double[] distance = new double[n], estimated = new double[n], walk = new double[n], jog = new double[n], hsr = new double[n], sprint = new double[n];
        double jogMaxMs = Math.Min(AnalyticsDefaults.JogMaxSpeedMs, config.HsrThresholdMs);
        var moments = new List<Moment>();
        var maxSpeed = new double?[n];
        int[] hsrEfforts = new int[n], sprintEfforts = new int[n], accels = new int[n], decels = new int[n];

        foreach (var segment in analysis.Segments)
        {
            int last = segment.Speed.Length - 1;
            bool[] inSprint = Covered(segment.Sprint, last);
            bool[] inHsrRun = Covered(segment.Hsr, last);
            for (int i = 0; i <= last; i++)
            {
                speed[segment.Index[i]] = segment.Speed[i];
                seen[segment.Index[i]] = segment.Seen[i];
            }
            int window = segment.Speed.Length - segment.PeakSpeed.Length; // window length − 1
            for (int w = 0; w < segment.PeakSpeed.Length; w++)
            {
                if (!double.IsNaN(segment.PeakSpeed[w]))
                {
                    int end = segment.Index[w + window]; // the window's last sample
                    maxSpeed[end] = Math.Max(maxSpeed[end] ?? 0, segment.PeakSpeed[w]);
                }
            }
            for (int i = 0; i < last; i++)
            {
                double metres = segment.Speed[i] * dt;
                distance[segment.Index[i + 1]] += metres;
                if (segment.Speed[i] <= AnalyticsDefaults.WalkMaxSpeedMs)
                {
                    walk[segment.Index[i + 1]] += metres;
                }
                else if (segment.Speed[i] <= jogMaxMs)
                {
                    jog[segment.Index[i + 1]] += metres;
                }
                if (segment.Estimated[i] || segment.Estimated[i + 1])
                {
                    estimated[segment.Index[i + 1]] += metres;
                }
                int decided = segment.Index[Math.Min(i + 1 + lag, last)];
                if (inSprint[i])
                {
                    sprint[decided] += metres;
                }
                else if (inHsrRun[i])
                {
                    hsr[decided] += metres;
                }
            }
            foreach (var run in segment.Hsr) { hsrEfforts[segment.Index[run.Start + hsrNeed]]++; }
            foreach (var run in segment.Sprint) { sprintEfforts[segment.Index[run.Start + sprintNeed]]++; }
            foreach (var run in segment.Accels) { accels[segment.Index[run.Start + accelNeed]]++; }
            foreach (var run in segment.Decels) { decels[segment.Index[run.Start + accelNeed]]++; }
            moments.AddRange(SeenMoments(segment, config, sampleRateHz));
        }

        // Turn the per-sample additions into running totals.
        for (int i = 1; i < n; i++)
        {
            distance[i] += distance[i - 1];
            estimated[i] += estimated[i - 1];
            walk[i] += walk[i - 1];
            jog[i] += jog[i - 1];
            hsr[i] += hsr[i - 1];
            sprint[i] += sprint[i - 1];
            hsrEfforts[i] += hsrEfforts[i - 1];
            sprintEfforts[i] += sprintEfforts[i - 1];
            accels[i] += accels[i - 1];
            decels[i] += decels[i - 1];
            maxSpeed[i] = maxSpeed[i - 1] is { } before ? Math.Max(maxSpeed[i] ?? 0, before) : maxSpeed[i];
        }
        return new ExternalLoadTimeline(speed, distance, hsr, sprint, hsrEfforts, sprintEfforts, accels, decels, maxSpeed, lag * dt, estimated, seen,
            walk, jog, [.. moments.OrderBy(m => m.StartIndex)]);
    }

    /// <summary>
    /// The segment's efforts as <see cref="Moment"/>s: those the camera saw, with a second to spare on both sides, and that
    /// don't look like a tracking error (<see cref="IsBelievable"/>). When a camera finds a lost player again it corrects
    /// their position at once, which reads as an enormous burst or stop, so nothing within a second of one is kept.
    /// </summary>
    private static IEnumerable<Moment> SeenMoments(Segment segment, AnalyticsConfig config, double sampleRateHz)
    {
        double dt = 1 / sampleRateHz;
        int margin = (int)Math.Round(AnalyticsDefaults.MomentMarginS * sampleRateHz);
        int peakReach = Math.Max(1, (int)Math.Round(config.PeakSpeedWindowS * sampleRateHz)) - 1; // PeakSpeed[w] is the mean of speeds w … w + peakReach

        Moment Effort(MomentKind kind, (int Start, int Length) run)
        {
            int end = run.Start + run.Length;
            int peak = Enumerable.Range(run.Start, run.Length).MaxBy(i => Math.Abs(segment.Accel[i]));
            return new Moment(kind, run.Start, peak, end, segment.Speed[run.Start], segment.Speed[end], run.Length * dt, RunDistance(segment.Speed, run, dt));
        }

        var efforts = segment.Accels.Select(run => Effort(MomentKind.Burst, run)).Concat(segment.Decels.Select(run => Effort(MomentKind.Stop, run))).ToList();
        foreach (var run in segment.Sprint.Where(run => run.Length > peakReach))
        {
            int fastest = Enumerable.Range(run.Start, run.Length - peakReach).MaxBy(w => segment.PeakSpeed[w]); // NaN sorts first, so it only wins when nothing was seen
            efforts.Add(new Moment(MomentKind.Sprint, run.Start, fastest + peakReach / 2, run.Start + run.Length,
                segment.Speed[run.Start], segment.PeakSpeed[fastest], run.Length * dt, RunDistance(segment.Speed, run, dt)));
        }

        var errors = efforts.Where(m => !IsBelievable(m)).ToList();
        foreach (var m in efforts)
        {
            int from = m.StartIndex - margin, to = m.EndIndex + margin;
            bool seen = from >= 0 && to < segment.Seen.Length && Enumerable.Range(from, to - from + 1).All(i => segment.Seen[i]);
            if (seen && !errors.Any(e => e.StartIndex <= to && e.EndIndex >= from))
            {
                yield return m with { StartIndex = segment.Index[m.StartIndex], PeakIndex = segment.Index[m.PeakIndex], EndIndex = segment.Index[m.EndIndex] };
            }
        }
    }

    /// <summary>
    /// Whether an effort is believable, or more likely the camera losing a player and finding them again. Acceleration falls in
    /// a straight line from A₀ when standing to nothing at the top speed S₀ (the acceleration–speed profile), so from speed v a
    /// burst of t seconds may reach S₀ − (S₀ − v) · e^(−A₀ t / S₀). A stop is judged by its mean deceleration,
    /// (v before − v after) / t, and a sprint by its best second, which can't pass S₀.
    /// These are our cut-offs, not human limits: <see cref="AnalyticsDefaults.BestStandingAccelMs2"/>, <see cref="AnalyticsDefaults.BestSprintSpeedMs"/>
    /// and <see cref="AnalyticsDefaults.MaxBelievableStopMs2"/>.
    /// </summary>
    public static bool IsBelievable(Moment m)
    {
        const double a0 = AnalyticsDefaults.BestStandingAccelMs2, s0 = AnalyticsDefaults.BestSprintSpeedMs;
        return m.Kind switch
        {
            MomentKind.Burst => m.ToMs <= s0 - (s0 - m.FromMs) * Math.Exp(-a0 * m.DurationS / s0),
            MomentKind.Stop => (m.FromMs - m.ToMs) / m.DurationS <= AnalyticsDefaults.MaxBelievableStopMs2,
            _ => m.ToMs <= s0,
        };
    }

    /// <summary>
    /// Window length in samples for a window in seconds: the largest odd number ≤ window × rate, and at least 3
    /// (10 Hz × 0.7 s = 7 samples; 25 Hz × 0.7 s = 17.5 → 17).
    /// </summary>
    public static int WindowSamples(double windowS, double sampleRateHz)
    {
        int samples = (int)Math.Floor(windowS * sampleRateHz + 1e-9);
        if (samples % 2 == 0)
        {
            samples--;
        }
        return Math.Max(MinWindowSamples, samples);
    }

    /// <summary>
    /// First-derivative Savitzky–Golay weights for a quadratic fit over 2m + 1 samples: wₖ = k / Σⱼ j², for k = −m … m
    /// (Savitzky &amp; Golay 1964). For 7 samples (m = 3) that is (−3, −2, −1, 0, 1, 2, 3) / 28. Differentiating the fitted
    /// curve instead of raw positions is what "smooth before differentiating" means.
    /// </summary>
    public static double[] DerivativeWeights(int windowSamples)
    {
        int half = windowSamples / 2;
        double sumOfSquares = 0;
        for (int j = -half; j <= half; j++)
        {
            sumOfSquares += j * j;
        }
        return [.. Enumerable.Range(-half, windowSamples).Select(k => k / sumOfSquares)];
    }

    /// <summary>One continuous tracked segment, analysed.</summary>
    /// <param name="Index">Input sample index of each segment sample.</param>
    /// <param name="Speed">Smoothed speed at each sample (m/s).</param>
    /// <param name="Estimated">Whether each sample's position was estimated (off camera, or a bridged glitch).</param>
    /// <param name="Seen">Whether each sample's speed rests only on camera-seen positions (see <see cref="ExternalLoadTimeline.SpeedSeen"/>).</param>
    /// <param name="PeakSpeed">Mean speed of each peak-speed window; entry w ends at sample w + window − 1. NaN unless every speed in it is seen.</param>
    /// <param name="Hsr">HSR effort runs (intervals).</param>
    /// <param name="Sprint">Sprint effort runs.</param>
    /// <param name="Accels">High-intensity acceleration runs.</param>
    /// <param name="Decels">High-intensity deceleration runs.</param>
    /// <param name="Accel">Acceleration at each sample (m/s²).</param>
    private sealed record Segment(int[] Index, double[] Speed, double[] Accel, bool[] Estimated, bool[] Seen, double[] PeakSpeed, List<(int Start, int Length)> Hsr, List<(int Start, int Length)> Sprint,
        List<(int Start, int Length)> Accels, List<(int Start, int Length)> Decels);

    private sealed record Analysis(List<Segment> Segments, int Rejected, double Dt);

    /// <summary>Steps 1–4 of <see cref="FromPositions"/> for each continuous segment.</summary>
    private static Analysis Analyse(IReadOnlyList<PositionSample> samples, double sampleRateHz, AnalyticsConfig config)
    {
        if (sampleRateHz <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRateHz), sampleRateHz, "Sample rate must be positive.");
        }
        double dt = 1.0 / sampleRateHz;
        int window = WindowSamples(config.SmoothingWindowS, sampleRateHz);
        double[] weights = DerivativeWeights(window);
        var (segments, rejected) = CleanSegments(samples, dt, config.MaxPlausibleSpeedMs, window);

        var result = new List<Segment>();
        foreach (var points in segments)
        {
            double[] vx = Derivative([.. points.Select(p => p.X)], dt, weights);
            double[] vy = Derivative([.. points.Select(p => p.Y)], dt, weights);
            double[] speed = [.. vx.Zip(vy, (x, y) => Math.Sqrt(x * x + y * y))];
            double[] accel = Derivative(speed, dt, weights);
            int intervals = speed.Length - 1;
            bool[] estimated = [.. points.Select(p => p.Estimated)];
            bool[] seen = SeenSpeeds(estimated, window / 2);
            result.Add(new Segment(
                [.. points.Select(p => p.Index)],
                speed,
                accel,
                estimated,
                seen,
                SeenMeans(speed, seen, Math.Max(1, (int)Math.Round(config.PeakSpeedWindowS * sampleRateHz))),
                Efforts(speed, intervals, i => speed[i] > config.HsrThresholdMs, config.HsrMinDwellS, dt),
                Efforts(speed, intervals, i => speed[i] > config.SprintThresholdMs, config.SprintMinDwellS, dt),
                Efforts(accel, intervals, i => accel[i] > config.AccelThresholdMs2, config.AccelMinDurationS, dt),
                Efforts(accel, intervals, i => accel[i] < config.DecelThresholdMs2, config.AccelMinDurationS, dt)));
        }
        return new Analysis(result, rejected, dt);
    }

    private readonly record struct Point(int Index, double X, double Y, bool Estimated);

    /// <summary>Step 1–2: drop or bridge impossible jumps and split the samples into continuous segments.</summary>
    private static (List<List<Point>> Segments, int Rejected) CleanSegments(IReadOnlyList<PositionSample> samples, double dt, double maxSpeedMs, int minSamples)
    {
        var segments = new List<List<Point>>();
        var current = new List<Point>();
        int rejected = 0;

        void Close()
        {
            if (current.Count >= minSamples)
            {
                segments.Add(current);
            }
            current = [];
        }

        bool Plausible(Point from, int index) =>
            samples[index].XM is { } x && samples[index].YM is { } y
            && samples[index].TimeS > samples[from.Index].TimeS
            && Math.Sqrt(Math.Pow(x - from.X, 2) + Math.Pow(y - from.Y, 2)) / (samples[index].TimeS - samples[from.Index].TimeS) <= maxSpeedMs;

        for (int i = 0; i < samples.Count; i++)
        {
            var sample = samples[i];
            if (sample.XM is not { } x || sample.YM is not { } y)
            {
                Close();
                continue;
            }
            var point = new Point(i, x, y, sample.Estimated);
            if (current.Count == 0)
            {
                current.Add(point);
                continue;
            }
            var lastGood = current[^1];
            if (sample.TimeS - samples[lastGood.Index].TimeS > 1.5 * dt)
            {
                Close(); // a time gap ends the segment
                current.Add(point);
                continue;
            }
            if (Plausible(lastGood, i))
            {
                current.Add(point);
                continue;
            }
            rejected++;
            bool nextIsBackOnTrack = i + 1 < samples.Count
                && samples[i + 1].TimeS - samples[lastGood.Index].TimeS <= 2.5 * dt
                && Plausible(lastGood, i + 1);
            if (nextIsBackOnTrack)
            {
                // One glitch: replace it with the straight line between its neighbours and keep the segment going.
                var next = samples[i + 1];
                double share = (sample.TimeS - samples[lastGood.Index].TimeS) / (next.TimeS - samples[lastGood.Index].TimeS);
                current.Add(new Point(i, lastGood.X + share * (next.XM!.Value - lastGood.X), lastGood.Y + share * (next.YM!.Value - lastGood.Y), Estimated: true));
            }
            else
            {
                Close(); // a real jump: the old track ends here and the next good sample starts a new one
            }
        }
        Close();
        return (segments, rejected);
    }

    /// <summary>Savitzky–Golay first derivative; the samples within half a window of each edge copy the nearest full-window value.</summary>
    private static double[] Derivative(double[] values, double dt, double[] weights)
    {
        int half = weights.Length / 2;
        var result = new double[values.Length];
        for (int i = half; i < values.Length - half; i++)
        {
            double sum = 0;
            for (int k = -half; k <= half; k++)
            {
                sum += weights[k + half] * values[i + k];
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

    /// <summary>
    /// A speed is camera-seen when every position in its smoothing window (±<paramref name="half"/> samples) was seen and
    /// it is at least half a window from the segment's edges, where the Savitzky–Golay speed is copied, not measured.
    /// </summary>
    private static bool[] SeenSpeeds(bool[] estimated, int half)
    {
        var seen = new bool[estimated.Length];
        for (int i = half; i < estimated.Length - half; i++)
        {
            seen[i] = true;
            for (int k = i - half; k <= i + half && seen[i]; k++)
            {
                seen[i] = !estimated[k];
            }
        }
        return seen;
    }

    /// <summary>
    /// Mean of every run of <paramref name="window"/> consecutive values (none if the series is shorter); NaN for a run
    /// that contains a speed the camera didn't fully see, so only what the camera saw can set a peak.
    /// </summary>
    private static double[] SeenMeans(double[] values, bool[] seenSpeed, int window)
    {
        if (values.Length < window)
        {
            return [];
        }
        var means = new double[values.Length - window + 1];
        for (int w = 0; w < means.Length; w++)
        {
            double sum = 0;
            bool seen = true;
            for (int k = w; k < w + window && seen; k++)
            {
                sum += values[k];
                seen = seenSpeed[k];
            }
            means[w] = seen ? sum / window : double.NaN;
        }
        return means;
    }

    /// <summary>Intervals needed to last <paramref name="seconds"/>: ⌈seconds / Δt⌉.</summary>
    private static int SamplesFor(double seconds, double dt) => (int)Math.Ceiling(seconds / dt - 1e-9);

    /// <summary>For each interval, whether it lies inside one of the runs.</summary>
    private static bool[] Covered(List<(int Start, int Length)> runs, int intervals)
    {
        var covered = new bool[intervals];
        foreach (var (start, length) in runs)
        {
            for (int i = start; i < start + length; i++)
            {
                covered[i] = true;
            }
        }
        return covered;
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
