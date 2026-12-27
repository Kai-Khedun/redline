namespace Redline.Analytics.External;

/// <summary>Distance in each speed zone (m). Fast is everything above high-speed running: slow GPS can't tell a sprint from a fast run.</summary>
public sealed record ZoneDistances(double WalkM, double JogM, double RunM, double FastM);

/// <summary>One position from a phone, watch or vest, in metres from a starting point (never a place on Earth).</summary>
/// <param name="TimeS">Seconds since the first fix.</param>
/// <param name="X">Metres east of the start.</param>
/// <param name="Y">Metres north of the start.</param>
/// <param name="AccuracyM">The device's own estimate of its error (radius, m), if it gives one.</param>
public readonly record struct LocalFix(double TimeS, double X, double Y, double? AccuracyM);

/// <summary>A cleaned point of a run.</summary>
/// <param name="TimeS">Seconds since the start.</param>
/// <param name="X">Metres east of the start.</param>
/// <param name="Y">Metres north of the start.</param>
/// <param name="SpeedMs">Speed at this point (m/s).</param>
/// <param name="StartsSegment">True for the first point after a pause: no line is drawn to it.</param>
public readonly record struct RunPoint(double TimeS, double X, double Y, double SpeedMs, bool StartsSegment);

/// <summary>What a consumer GPS recording can honestly say.</summary>
/// <param name="Path">Cleaned path.</param>
/// <param name="DurationS">First to last fix, without pauses (s).</param>
/// <param name="MovingS">Time spent moving (s).</param>
/// <param name="DistanceM">Distance covered while moving (m).</param>
/// <param name="FastestMs">Mean speed of the fastest 5 seconds (m/s), or null for recordings shorter than that.</param>
/// <param name="FastestStartS">When those 5 seconds began.</param>
/// <param name="SampleRateHz">Typical fixes per second.</param>
/// <param name="MedianAccuracyM">Median of the device's own error estimates (m), if given.</param>
/// <param name="UsedFixes">Fixes kept.</param>
/// <param name="DroppedFixes">Fixes left out (inaccurate, out of order or impossible).</param>
/// <param name="Cleaned">The fixes that were kept, before any smoothing: what <see cref="ExternalLoad"/> needs for fast recordings.</param>
public sealed record GpsRunResult(IReadOnlyList<RunPoint> Path, double DurationS, double MovingS, double DistanceM, double? FastestMs, double? FastestStartS,
    double SampleRateHz, double? MedianAccuracyM, int UsedFixes, int DroppedFixes, IReadOnlyList<LocalFix> Cleaned)
{
    /// <summary>
    /// Whether single sprints can be trusted. At one reading a second they can't: the distance measured over the same 10 m
    /// sprint varied by 77% (CV; Jennings et al. 2010, IJSPP 5(3):328–341); 10 Hz units are the ones shown to be valid
    /// (Scott, Scott &amp; Kelly 2016, J Strength Cond Res 30(5):1470–1490).
    /// </summary>
    public bool SprintsAreReliable => SampleRateHz >= AnalyticsDefaults.GpsSprintMinRateHz;
}

/// <summary>Distance and speed from a phone, watch or vest recording.</summary>
public static class GpsRun
{
    private const double EarthRadiusM = 6_371_008.8;

    /// <summary>
    /// Latitude and longitude to metres from an origin (equirectangular projection): x = R · cos φ₀ · Δλ, y = R · Δφ. The
    /// error is about 1 m over 3 km, plus up to 0.3% from treating the Earth as a sphere: below the device's own.
    /// Source: Snyder 1987, Map Projections: A Working Manual, USGS Professional Paper 1395 (equidistant cylindrical).
    /// </summary>
    /// <param name="originLatDeg">Latitude of the starting point (°).</param>
    /// <param name="originLonDeg">Longitude of the starting point (°).</param>
    /// <param name="latDeg">Latitude (°).</param>
    /// <param name="lonDeg">Longitude (°).</param>
    public static (double X, double Y) ToMetres(double originLatDeg, double originLonDeg, double latDeg, double lonDeg)
    {
        double toRadians = Math.PI / 180;
        return (EarthRadiusM * Math.Cos(originLatDeg * toRadians) * (lonDeg - originLonDeg) * toRadians, EarthRadiusM * (latDeg - originLatDeg) * toRadians);
    }

    /// <summary>
    /// Puts a vest's fixes on an even clock, which <see cref="ExternalLoad"/> needs: one sample every 1/rate seconds from the
    /// first fix. Between two fixes at most 0.5 s apart (<see cref="AnalyticsDefaults.VestBridgeGapS"/>) the position is on the
    /// straight line between them: p(t) = a + (b − a) · (t − tₐ) / (t_b − tₐ). Where a reading was missing the sample is
    /// marked estimated, so it adds distance but never top speed. Across a longer gap there is no position.
    /// </summary>
    /// <param name="fixes">Cleaned fixes in time order (<see cref="GpsRunResult.Cleaned"/>).</param>
    /// <param name="sampleRateHz">Fixes per second the vest records.</param>
    public static List<PositionSample> OnEvenClock(IReadOnlyList<LocalFix> fixes, double sampleRateHz)
    {
        const double sameMomentS = 1e-6;
        double stepS = 1 / sampleRateHz;
        double longestStepS = 1.5 * stepS; // more than this between two fixes and at least one is missing
        var samples = new List<PositionSample>();
        int next = 1;
        for (int i = 0; fixes.Count > 1 && i * stepS <= fixes[^1].TimeS - fixes[0].TimeS + sameMomentS; i++)
        {
            double t = fixes[0].TimeS + i * stepS;
            while (next < fixes.Count - 1 && fixes[next].TimeS < t - sameMomentS)
            {
                next++;
            }
            var (a, b) = (fixes[next - 1], fixes[next]);
            double gapS = b.TimeS - a.TimeS;
            double share = Math.Clamp((t - a.TimeS) / gapS, 0, 1);
            bool measured = share * gapS < sameMomentS || (1 - share) * gapS < sameMomentS;
            samples.Add(measured || gapS <= AnalyticsDefaults.VestBridgeGapS
                ? new PositionSample(t, a.X + share * (b.X - a.X), a.Y + share * (b.Y - a.Y), Estimated: !measured && gapS > longestStepS)
                : new PositionSample(t, null, null));
        }
        return samples;
    }

    /// <summary>
    /// 1. Drop fixes the device calls worse than 25 m, fixes out of order, and jumps faster than 12 m/s.
    /// 2. A gap of more than 10 s is a pause: a new segment starts and no distance is counted across it.
    /// 3. Smooth each segment with a centred moving average (shorter at the ends, so ends don't shrink): over ±2 s for
    ///    phones and watches, whose single readings jump about; over ±0.35 s from 8 Hz up, where ±2 s would flatten a
    ///    3-second sprint. At 1 Hz that flattening is the price: bursts under about 9 s read slow, and tight turns short.
    /// 4. Distance = Σ straight lines between smoothed points, counting only steps faster than 0.5 m/s: GPS wanders by a
    ///    few metres while you stand still, and that isn't running.
    /// 5. Fastest = the highest mean speed over any 5 seconds in a segment. A single second is mostly GPS error at 1 Hz.
    /// The method is ours; the limits it respects are from Jennings et al. 2010 and Scott et al. 2016 (see
    /// <see cref="GpsRunResult.SprintsAreReliable"/>), and its constants are marked as assumptions where they are.
    /// </summary>
    /// <param name="fixes">Fixes in the order they were recorded.</param>
    public static GpsRunResult FromFixes(IReadOnlyList<LocalFix> fixes)
    {
        var kept = new List<LocalFix>(fixes.Count);
        foreach (var fix in fixes)
        {
            if (fix.AccuracyM > AnalyticsDefaults.GpsMaxErrorM)
            {
                continue;
            }
            if (kept.Count > 0)
            {
                double dt = fix.TimeS - kept[^1].TimeS;
                if (dt <= 0 || Distance(fix, kept[^1]) / dt > AnalyticsDefaults.MaxPlausibleSpeedMs)
                {
                    continue;
                }
            }
            kept.Add(fix);
        }

        var gaps = kept.Zip(kept.Skip(1), (a, b) => b.TimeS - a.TimeS).Order().ToList();
        double rate = gaps.Count == 0 ? 0 : 1 / Middle(gaps);
        double reachS = rate >= AnalyticsDefaults.GpsSprintMinRateHz ? AnalyticsDefaults.SmoothingWindowS / 2 : AnalyticsDefaults.GpsSmoothingReachS;

        var path = new List<RunPoint>(kept.Count);
        double duration = 0, moving = 0, distance = 0;
        double? fastest = null, fastestStart = null;
        for (int start = 0; start < kept.Count;)
        {
            int end = start + 1;
            while (end < kept.Count && kept[end].TimeS - kept[end - 1].TimeS <= AnalyticsDefaults.GpsPauseGapS)
            {
                end++;
            }
            var segment = Smooth(kept.GetRange(start, end - start), reachS);
            var along = new double[segment.Count]; // distance from the segment's start, for the fastest 5 s
            for (int i = 1; i < segment.Count; i++)
            {
                double dt = segment[i].TimeS - segment[i - 1].TimeS;
                double step = Distance(segment[i], segment[i - 1]);
                along[i] = along[i - 1] + step;
                duration += dt;
                if (step / dt >= AnalyticsDefaults.GpsStandingSpeedMs)
                {
                    moving += dt;
                    distance += step;
                }
            }
            for (int i = 0, j = 0; i < segment.Count; i++)
            {
                while (j < segment.Count && segment[j].TimeS - segment[i].TimeS < AnalyticsDefaults.GpsFastestWindowS)
                {
                    j++;
                }
                if (j == segment.Count)
                {
                    break;
                }
                double speed = (along[j] - along[i]) / (segment[j].TimeS - segment[i].TimeS);
                if (speed > (fastest ?? 0))
                {
                    (fastest, fastestStart) = (speed, segment[i].TimeS);
                }
            }
            for (int i = 0; i < segment.Count; i++)
            {
                int a = Math.Max(0, i - 1), b = Math.Min(segment.Count - 1, i + 1);
                double speed = a == b ? 0 : (along[b] - along[a]) / (segment[b].TimeS - segment[a].TimeS);
                path.Add(new RunPoint(segment[i].TimeS, segment[i].X, segment[i].Y, speed, i == 0));
            }
            start = end;
        }

        var errors = kept.Where(f => f.AccuracyM is not null).Select(f => f.AccuracyM!.Value).Order().ToList();
        return new GpsRunResult(path, duration, moving, distance, fastest, fastestStart, rate, errors.Count == 0 ? null : Middle(errors), kept.Count, fixes.Count - kept.Count, kept);
    }

    /// <summary>
    /// The run's distance split by speed: each step between two points of the path goes to the zone of its own speed (walking
    /// to 7.2 km/h, jogging to 14.4, running to the high-speed threshold, then fast). Steps slower than 0.5 m/s are GPS
    /// wander and count nowhere, as in <see cref="FromFixes"/>, so the zones add up to <see cref="GpsRunResult.DistanceM"/>.
    /// </summary>
    public static ZoneDistances Zones(IReadOnlyList<RunPoint> path, double hsrThresholdMs)
    {
        double walk = 0, jog = 0, run = 0, fast = 0;
        for (int i = 1; i < path.Count; i++)
        {
            if (path[i].StartsSegment)
            {
                continue; // a pause, not a step
            }
            double dx = path[i].X - path[i - 1].X, dy = path[i].Y - path[i - 1].Y;
            double step = Math.Sqrt(dx * dx + dy * dy);
            double speed = step / (path[i].TimeS - path[i - 1].TimeS);
            if (speed < AnalyticsDefaults.GpsStandingSpeedMs) { continue; }
            if (speed <= AnalyticsDefaults.WalkMaxSpeedMs) { walk += step; }
            else if (speed <= AnalyticsDefaults.JogMaxSpeedMs) { jog += step; }
            else if (speed <= hsrThresholdMs) { run += step; }
            else { fast += step; }
        }
        return new ZoneDistances(walk, jog, run, fast);
    }

    private static List<LocalFix> Smooth(List<LocalFix> segment, double reachS)
    {
        var smooth = new List<LocalFix>(segment.Count);
        for (int i = 0; i < segment.Count; i++)
        {
            smooth.Add(SmoothAt(segment, i, reachS));
        }
        return smooth;
    }

    /// <summary>One fix at the mean position of those within <paramref name="reachS"/> seconds either side of it.</summary>
    internal static LocalFix SmoothAt(List<LocalFix> segment, int i, double reachS)
    {
        // The same reach on both sides, so a straight run stays exactly as long as it was.
        double sumX = segment[i].X, sumY = segment[i].Y;
        int reach = 0;
        while (i - reach - 1 >= 0 && i + reach + 1 < segment.Count
            && segment[i].TimeS - segment[i - reach - 1].TimeS <= reachS
            && segment[i + reach + 1].TimeS - segment[i].TimeS <= reachS)
        {
            reach++;
            sumX += segment[i - reach].X + segment[i + reach].X;
            sumY += segment[i - reach].Y + segment[i + reach].Y;
        }
        int count = reach * 2 + 1;
        return segment[i] with { X = sumX / count, Y = sumY / count };
    }

    internal static double Distance(LocalFix a, LocalFix b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double Middle(List<double> sorted) => sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
}
