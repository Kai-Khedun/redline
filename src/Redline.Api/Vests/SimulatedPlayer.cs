namespace Redline.Api.Vests;

/// <summary>
/// A pretend player in a pretend vest: walks, jogs, runs and now and then sprints around a pitch, ten readings a second, with
/// the wander real GPS has. For showing and testing Redline without vests, and always labelled as simulated. The same seed
/// always gives the same session. The paces and their shares are made up to look like training; nothing is compared with them.
/// </summary>
public sealed class SimulatedPlayer(int seed)
{
    public const int RateHz = 10;
    private const double StepS = 1.0 / RateHz;
    private const double HalfLengthM = 48, HalfWidthM = 30;
    private const double MaxAccelMs2 = 3.5;
    private const double SharpestTurnRadS = 2.2;

    // GPS wanders slowly by about half a metre and jumps by about a centimetre between readings.
    private const double WanderM = 0.5, WanderLastsS = 60, JitterM = 0.01;

    /// <summary>Pace (m/s), how often it is chosen, and for how long (s).</summary>
    private static readonly (double Ms, double Share, double FromS, double ToS)[] Paces =
        [(1.2, 0.46, 5, 14), (2.6, 0.30, 5, 12), (4.3, 0.15, 3, 7), (6.2, 0.06, 2, 4), (8.0, 0.03, 3, 4.5)];

    private readonly Random _random = new(seed);
    private double _x = seed % 7 * 8 - 24, _y = seed % 5 * 9 - 18, _heading = seed, _speed;
    private double _targetX, _targetY, _wantedMs = Paces[0].Ms, _paceLeftS;
    private double _wanderX, _wanderY;

    /// <summary>How far they really went, to check the measured distance against.</summary>
    public double TrueDistanceM { get; private set; }

    /// <summary>The next reading: metres from the middle of the pitch, as the vest measured them.</summary>
    public (double X, double Y) Step()
    {
        _paceLeftS -= StepS;
        if (_paceLeftS <= 0)
        {
            NextPace();
        }
        double wantedHeading = Math.Atan2(_targetY - _y, _targetX - _x);
        double turn = Math.IEEERemainder(wantedHeading - _heading, 2 * Math.PI);
        double sharpest = SharpestTurnRadS * StepS / (1 + _speed / 4); // nobody turns on the spot at full speed
        _heading += Math.Clamp(turn, -sharpest, sharpest);
        _speed += Math.Clamp(_wantedMs - _speed, -MaxAccelMs2 * StepS, MaxAccelMs2 * StepS);
        _x += _speed * StepS * Math.Cos(_heading);
        _y += _speed * StepS * Math.Sin(_heading);
        TrueDistanceM += _speed * StepS;

        double keep = Math.Exp(-StepS / WanderLastsS), push = WanderM * Math.Sqrt(1 - keep * keep);
        (_wanderX, _wanderY) = (_wanderX * keep + push * Normal(), _wanderY * keep + push * Normal());
        return (_x + _wanderX + JitterM * Normal(), _y + _wanderY + JitterM * Normal());
    }

    private void NextPace()
    {
        double pick = _random.NextDouble();
        var pace = Paces.First(p => (pick -= p.Share) < 0 || p == Paces[^1]);
        _wantedMs = pace.Ms * (0.93 + 0.14 * _random.NextDouble());
        _paceLeftS = pace.FromS + (pace.ToS - pace.FromS) * _random.NextDouble();
        // Fast runs go to the far side, so there is room for them.
        double side = pace.Ms > 4 ? -Math.Sign(_x) * (0.6 + 0.4 * _random.NextDouble()) : 2 * _random.NextDouble() - 1;
        (_targetX, _targetY) = (HalfLengthM * side, HalfWidthM * (2 * _random.NextDouble() - 1));
    }

    private double Normal() => Math.Sqrt(-2 * Math.Log(1 - _random.NextDouble())) * Math.Cos(2 * Math.PI * _random.NextDouble());
}
