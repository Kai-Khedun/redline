using Redline.Domain;

namespace Redline.Seeder.Model;

/// <summary>A literature-derived mean ± SD.</summary>
internal readonly record struct Prior(double Mean, double Sd)
{
    public double Cv => Sd / Mean;
    public bool Contains(double value) => value >= Mean - Sd && value <= Mean + Sd;
}

/// <summary>Per-90-minute match demands for one position group.</summary>
internal sealed record PositionProfile(
    Position Position,
    Prior TotalDistanceM,
    Prior HsrDistanceM,
    Prior SprintDistanceM,
    Prior PeakSpeedKmh,
    Prior Accels,
    Prior Decels);

/// <summary>
/// Match priors (mean ± SD per 90 min) from the brief §7.3 / research notes §5.6, derived from
/// Baptista et al. 2019 (PMC6448870), Mallo et al. 2015 (PMC4633253) and Gualtieri et al. 2023 (PMC9968809).
/// HSR is the 19.8–25.2 km/h band (sprint excluded). The GK row and the &gt; 3 m/s² accel/decel counts are
/// our estimates [UNVERIFIED], with decels &gt; accels as reported by Harper et al. 2019.
/// </summary>
internal static class PositionalPriors
{
    public static readonly IReadOnlyDictionary<Position, PositionProfile> ByPosition = new Dictionary<Position, PositionProfile>
    {
        [Position.GK] = new(Position.GK, new(5_500, 500), new(60, 30), new(5, 5), new(24.0, 1.5), new(3, 2), new(3, 2)),
        [Position.CB] = new(Position.CB, new(10_000, 600), new(400, 100), new(120, 60), new(30.5, 1.0), new(10, 4), new(14, 5)),
        [Position.FB] = new(Position.FB, new(10_700, 600), new(650, 150), new(280, 100), new(32.0, 1.0), new(14, 5), new(18, 6)),
        [Position.CM] = new(Position.CM, new(11_500, 700), new(550, 130), new(140, 70), new(30.5, 1.0), new(11, 4), new(15, 5)),
        [Position.W] = new(Position.W, new(11_100, 700), new(700, 150), new(320, 110), new(32.5, 1.0), new(15, 5), new(19, 6)),
        [Position.FW] = new(Position.FW, new(10_600, 600), new(650, 150), new(290, 110), new(32.0, 1.0), new(14, 5), new(17, 6)),
    };

    /// <summary>
    /// Share of a prior's variance that comes from stable between-player differences; the rest is
    /// match-to-match noise. 40/60 is an assumption, chosen so the combined spread matches the prior SD.
    /// </summary>
    public const double BetweenPlayerVarianceShare = 0.4;

    public static double PlayerCv(Prior prior) => prior.Cv * Math.Sqrt(BetweenPlayerVarianceShare);

    public static double MatchCv(Prior prior) => prior.Cv * Math.Sqrt(1 - BetweenPlayerVarianceShare);
}
