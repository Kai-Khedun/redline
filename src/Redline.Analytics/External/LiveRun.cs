namespace Redline.Analytics.External;

/// <summary>
/// A phone's run while it is still going: the same numbers as <see cref="GpsRun.FromFixes"/> would give for all its fixes
/// so far, but kept up to date one fix at a time. A fix can only change the smoothing of the 2 seconds before it, so
/// everything older is settled: it is added to the totals once and then forgotten. The work per fix stays the same however
/// long the run is, and only the last few seconds of positions are ever kept.
/// Phones only: it smooths over ±2 s, which <see cref="GpsRun"/> does below 8 readings a second.
/// </summary>
public sealed class LiveRun
{
    /// <summary>Points a "speed now" is averaged over, plus the one before them that the first of them is measured from.</summary>
    private const int SpeedPoints = 3;

    /// <summary>Fixes of the current stretch that a later answer can still need.</summary>
    private readonly List<LocalFix> _fixes = [];
    /// <summary>The first of <see cref="_fixes"/> whose smoothed position can still change.</summary>
    private int _firstUnsettled;
    private Totals _settled = new();
    private LocalFix? _last;

    /// <summary>
    /// Adds a fix, by the rules of <see cref="GpsRun.FromFixes"/>: inaccurate, late or impossible ones are left out, and
    /// after 10 s of silence a new stretch starts.
    /// </summary>
    /// <param name="fix">The newest fix.</param>
    public void Add(LocalFix fix)
    {
        if (fix.AccuracyM > AnalyticsDefaults.GpsMaxErrorM)
        {
            return;
        }
        if (_last is { } last)
        {
            double dt = fix.TimeS - last.TimeS;
            if (dt <= 0 || GpsRun.Distance(fix, last) / dt > AnalyticsDefaults.MaxPlausibleSpeedMs)
            {
                return;
            }
            if (dt > AnalyticsDefaults.GpsPauseGapS)
            {
                Settle(_settled, upTo: _fixes.Count); // nothing after a pause changes what came before it
                _settled.StartStretch();
                _fixes.Clear();
                _firstUnsettled = 0;
            }
        }
        _last = fix;
        _fixes.Add(fix);

        int settledUpTo = _firstUnsettled;
        while (fix.TimeS - _fixes[settledUpTo].TimeS > AnalyticsDefaults.GpsSmoothingReachS)
        {
            settledUpTo++;
        }
        Settle(_settled, settledUpTo);
        _firstUnsettled = settledUpTo;

        // Smoothing looks back 2 s from the first unsettled fix, so anything older can go.
        int old = 0;
        while (_fixes[_firstUnsettled].TimeS - _fixes[old].TimeS > AnalyticsDefaults.GpsSmoothingReachS)
        {
            old++;
        }
        _fixes.RemoveRange(0, old);
        _firstUnsettled -= old;
    }

    /// <summary>The run up to the last fix.</summary>
    public LiveRunNow Now()
    {
        var totals = _settled.Copy();
        Settle(totals, upTo: _fixes.Count);
        return totals.Read();
    }

    /// <summary>How many positions are being remembered (for the test that checks it stays a few seconds' worth).</summary>
    public int RememberedFixes => _fixes.Count;

    private void Settle(Totals totals, int upTo)
    {
        for (int i = _firstUnsettled; i < upTo; i++)
        {
            totals.Add(GpsRun.SmoothAt(_fixes, i, AnalyticsDefaults.GpsSmoothingReachS));
        }
    }

    /// <summary>A smoothed point and how far along its stretch it is.</summary>
    private readonly record struct Point(double TimeS, double X, double Y, double AlongM, int Stretch);

    /// <summary>Everything <see cref="GpsRun.FromFixes"/> adds up, kept as a running total.</summary>
    private sealed class Totals
    {
        private double _durationS, _distanceM;
        private double? _fastestMs;
        private int _stretch;
        private int _points;
        /// <summary>Points whose 5 seconds aren't over yet, oldest first.</summary>
        private Queue<Point> _waiting = new();
        /// <summary>The newest points, for the speed now.</summary>
        private List<Point> _recent = [];

        public Totals Copy()
        {
            var copy = (Totals)MemberwiseClone();
            copy._waiting = new Queue<Point>(_waiting);
            copy._recent = [.. _recent];
            return copy;
        }

        public void StartStretch()
        {
            _stretch++;
            _waiting.Clear();
        }

        public void Add(LocalFix smooth)
        {
            double along = 0;
            if (_recent.Count > 0 && _recent[^1] is var before && before.Stretch == _stretch)
            {
                double dt = smooth.TimeS - before.TimeS;
                double step = Math.Sqrt((smooth.X - before.X) * (smooth.X - before.X) + (smooth.Y - before.Y) * (smooth.Y - before.Y));
                along = before.AlongM + step;
                _durationS += dt;
                if (step / dt >= AnalyticsDefaults.GpsStandingSpeedMs)
                {
                    _distanceM += step;
                }
            }
            var point = new Point(smooth.TimeS, smooth.X, smooth.Y, along, _stretch);
            while (_waiting.TryPeek(out var start) && point.TimeS - start.TimeS >= AnalyticsDefaults.GpsFastestWindowS)
            {
                double speed = (point.AlongM - start.AlongM) / (point.TimeS - start.TimeS);
                if (speed > (_fastestMs ?? 0))
                {
                    _fastestMs = speed;
                }
                _waiting.Dequeue();
            }
            _waiting.Enqueue(point);
            _points++;
            _recent.Add(point);
            if (_recent.Count > SpeedPoints + 1)
            {
                _recent.RemoveAt(0);
            }
        }

        public LiveRunNow Read()
        {
            var last = _recent.Count > 0 ? _recent[^1] : default;
            double? speed = _points < SpeedPoints ? null : Enumerable.Range(_recent.Count - SpeedPoints, SpeedPoints).Average(SpeedAt);
            return new LiveRunNow(last.X, last.Y, speed, _distanceM, _fastestMs, _durationS);
        }

        /// <summary>From the point before to the point after, within the same stretch.</summary>
        private double SpeedAt(int i)
        {
            var here = _recent[i];
            var from = i > 0 && _recent[i - 1].Stretch == here.Stretch ? _recent[i - 1] : here;
            var to = i < _recent.Count - 1 && _recent[i + 1].Stretch == here.Stretch ? _recent[i + 1] : here;
            return to.TimeS > from.TimeS ? (to.AlongM - from.AlongM) / (to.TimeS - from.TimeS) : 0;
        }
    }
}

/// <summary>A run in progress. See <see cref="GpsRunResult"/> for what the totals mean.</summary>
/// <param name="X">Metres east of the start.</param>
/// <param name="Y">Metres north of the start.</param>
/// <param name="SpeedMs">Mean speed over the newest three smoothed points (m/s), or null before there are three: a phone's single-second speed jumps about too much to show.</param>
/// <param name="DistanceM">Distance covered while moving (m).</param>
/// <param name="FastestMs">Mean speed of the fastest 5 seconds (m/s), or null before the first 5 seconds are over.</param>
/// <param name="DurationS">Time so far, without pauses (s).</param>
public readonly record struct LiveRunNow(double X, double Y, double? SpeedMs, double DistanceM, double? FastestMs, double DurationS);
