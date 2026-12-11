namespace Redline.Seeder.Model;

/// <summary>
/// Banister impulse-response (fitness–fatigue) model, used only to generate believable synthetic data.
/// Each day's training load (sRPE, AU) is added to a slow "fitness" component (time constant 42 days) and a
/// fast "fatigue" component (7 days), both decaying exponentially (Banister et al. 1975; brief §7.1).
///
///   fitness_t = fitness_(t−1) × e^(−1/42) + load_t
///   fatigue_t = fatigue_(t−1) × e^(−1/7)  + load_t
///
/// <see cref="FatigueBalance"/> compares the two as average daily loads: how much more the athlete has done
/// recently than they are adapted to. It drives wellness, HRV and CMJ so they move together after hard weeks.
/// This is a generator detail, not a Redline metric, so it is never shown in the product.
/// </summary>
internal sealed class FitnessFatigueModel
{
    public const double FitnessTimeConstantDays = 42.0;
    public const double FatigueTimeConstantDays = 7.0;

    /// <summary>Floor (AU/day) for the denominator so a long lay-off does not blow the balance up.</summary>
    private const double MinLongTermDailyLoadAu = 150.0;

    private static readonly double FitnessDecay = Math.Exp(-1.0 / FitnessTimeConstantDays);
    private static readonly double FatigueDecay = Math.Exp(-1.0 / FatigueTimeConstantDays);

    public FitnessFatigueModel(double typicalDailyLoadAu)
    {
        // Start at steady state for the athlete's usual load, so day 1 is neither fresh nor fatigued.
        Fitness = typicalDailyLoadAu / (1 - FitnessDecay);
        Fatigue = typicalDailyLoadAu / (1 - FatigueDecay);
    }

    public double Fitness { get; private set; }
    public double Fatigue { get; private set; }

    /// <summary>Exponentially weighted recent daily load (≈ 7-day time constant), AU/day.</summary>
    public double RecentDailyLoadAu => Fatigue * (1 - FatigueDecay);

    /// <summary>Exponentially weighted long-term daily load (≈ 42-day time constant), AU/day.</summary>
    public double LongTermDailyLoadAu => Fitness * (1 - FitnessDecay);

    /// <summary>
    /// (recent − long-term) / long-term. 0 = steady state, +0.5 = recent load 50% above what the athlete is used to,
    /// negative = fresher than usual (e.g. during a lay-off).
    /// </summary>
    public double FatigueBalance =>
        (RecentDailyLoadAu - LongTermDailyLoadAu) / Math.Max(LongTermDailyLoadAu, MinLongTermDailyLoadAu);

    /// <summary>Adds one day. A rest day is load 0, not missing.</summary>
    public void Advance(double loadAu)
    {
        Fitness = Fitness * FitnessDecay + loadAu;
        Fatigue = Fatigue * FatigueDecay + loadAu;
    }
}
