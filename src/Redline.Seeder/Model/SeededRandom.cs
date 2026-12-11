namespace Redline.Seeder.Model;

/// <summary>
/// Deterministic random numbers. Each athlete (and each match) gets its own stream derived from the seed,
/// so changing one athlete's logic never reshuffles everyone else's data.
/// </summary>
internal sealed class SeededRandom
{
    private readonly Random _random;

    public SeededRandom(int seed) => _random = new Random(seed);

    /// <summary>A stream for (seed, part1, part2, ...). Uses a stable FNV-1a hash, never string.GetHashCode (randomised per process).</summary>
    public static SeededRandom For(int seed, params int[] parts)
    {
        unchecked
        {
            uint hash = 2166136261;
            hash = (hash ^ (uint)seed) * 16777619;
            foreach (int part in parts)
            {
                hash = (hash ^ (uint)part) * 16777619;
            }
            return new SeededRandom((int)(hash & 0x7FFFFFFF));
        }
    }

    public double NextDouble() => _random.NextDouble();

    public double Uniform(double min, double max) => min + (max - min) * _random.NextDouble();

    /// <summary>Integer in [minInclusive, maxExclusive).</summary>
    public int Int(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

    public bool Chance(double probability) => _random.NextDouble() < probability;

    /// <summary>Normal(mean, sd) via the Box–Muller transform.</summary>
    public double Normal(double mean, double sd)
    {
        double u1 = 1.0 - _random.NextDouble(); // (0, 1], avoids ln(0)
        double u2 = _random.NextDouble();
        double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return mean + sd * z;
    }

    /// <summary>
    /// A positive multiplier with mean 1 and coefficient of variation <paramref name="cv"/> (log-normal).
    /// Keeps distances and counts positive even when the CV is large (sprint distance CV ≈ 50%).
    /// </summary>
    public double LogNormalFactor(double cv)
    {
        if (cv <= 0)
        {
            return 1.0;
        }
        double sigma = Math.Sqrt(Math.Log(1 + cv * cv));
        return Math.Exp(Normal(-sigma * sigma / 2.0, sigma));
    }
}
