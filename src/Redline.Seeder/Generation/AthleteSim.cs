using Redline.Domain;
using Redline.Seeder.Model;

namespace Redline.Seeder.Generation;

/// <summary>Stable, per-athlete characteristics sampled once from the priors.</summary>
internal sealed record AthleteTraits(
    double TotalDistanceMultiplier,
    double HsrMultiplier,
    double SprintMultiplier,
    double AccelMultiplier,
    double DecelMultiplier,
    double TypicalMatchPeakKmh,
    double MaxSprintSpeedMs,
    double RpeOffset,
    double[] WellnessBase,
    double WellnessNoiseSd,
    bool AlwaysAnswersThree,
    double CheckInCompliance,
    double LnRmssdBase,
    double LnRmssdNoiseSd,
    double RestingHrBase,
    double SleepHoursBase,
    double CmjBaseCm,
    double TimeToTakeOffS,
    double TypicalDailyLoadAu)
{
    public static AthleteTraits Sample(RosterEntry entry, SeededRandom rng)
    {
        var p = PositionalPriors.ByPosition[entry.Position];
        bool youth = entry.Key == Roster.Kayden;

        // Typical match peak: between-player SD 0.8 km/h; with 0.5 km/h match-to-match noise the total SD ≈ 0.94 (prior 1.0).
        // Kept within ±0.5 km/h of the prior mean: one starter often *is* the position average (e.g. the lone striker).
        double typicalPeakKmh = youth
            ? 30.8
            : Math.Clamp(rng.Normal(p.PeakSpeedKmh.Mean, 0.8), p.PeakSpeedKmh.Mean - 0.5, p.PeakSpeedKmh.Mean + 0.5);
        // Tested maximal sprint speed sits a little above the usual match peak.
        double mssMs = typicalPeakKmh / Analytics.AnalyticsDefaults.KmhPerMs + rng.Uniform(0.15, 0.40);

        bool usualStarter = entry.InMatchdayPool && entry.DepthRank <= StartersAt(entry.Position);

        return new AthleteTraits(
            TotalDistanceMultiplier: PlayerMultiplier(rng, p.TotalDistanceM) * (youth ? 0.96 : 1.0),
            HsrMultiplier: PlayerMultiplier(rng, p.HsrDistanceM),
            SprintMultiplier: PlayerMultiplier(rng, p.SprintDistanceM),
            AccelMultiplier: PlayerMultiplier(rng, p.Accels),
            DecelMultiplier: PlayerMultiplier(rng, p.Decels),
            TypicalMatchPeakKmh: typicalPeakKmh,
            MaxSprintSpeedMs: mssMs,
            RpeOffset: rng.Normal(0, 0.35),
            WellnessBase: [.. Enumerable.Range(0, 5).Select(_ => Math.Clamp(rng.Normal(3.7, 0.3), 2.9, 4.5))],
            WellnessNoiseSd: rng.Uniform(0.35, 0.50),
            AlwaysAnswersThree: entry.Key is Roster.Pieter or Roster.Ricardo,
            CheckInCompliance: rng.Uniform(0.86, 0.95),
            LnRmssdBase: rng.Uniform(3.8, 4.6),
            LnRmssdNoiseSd: rng.Uniform(0.14, 0.20),
            RestingHrBase: Math.Clamp(rng.Normal(52, 4), 42, 64),
            SleepHoursBase: rng.Uniform(7.0, 8.3),
            CmjBaseCm: Math.Clamp(rng.Normal(entry.Position == Position.GK ? 41 : 39.5, 3.0), 33, 47),
            TimeToTakeOffS: rng.Uniform(0.78, 0.90),
            TypicalDailyLoadAu: youth ? 240 : usualStarter ? 330 : 260);
    }

    /// <summary>
    /// Between-player multiplier (mean 1, CV = the player share of the prior CV), truncated to ±0.8 prior SD:
    /// a demo squad with no positional outliers, so per-position averages stay inside the literature range.
    /// </summary>
    private static double PlayerMultiplier(SeededRandom rng, Prior prior)
    {
        double factor = rng.LogNormalFactor(PositionalPriors.PlayerCv(prior));
        return Math.Clamp(factor, 1 - 0.8 * prior.Cv, 1 + 0.8 * prior.Cv);
    }

    private static int StartersAt(Position position) =>
        Roster.Formation.First(f => f.Position == position).Starters;
}

/// <summary>Simulation state for one athlete.</summary>
internal sealed class AthleteSim
{
    public required RosterEntry Entry { get; init; }
    public required Athlete Athlete { get; init; }
    public required AthleteTraits Traits { get; init; }
    /// <summary>The athlete's own daily random stream, consumed in day order.</summary>
    public required SeededRandom Rng { get; init; }
    public required FitnessFatigueModel Model { get; init; }
    public required int JoinDay { get; init; }
    public required IReadOnlyList<InjuryPlan> Injuries { get; init; }
    public List<ConsentRecord> Consents { get; } = [];

    /// <summary>Matches played so far (day index, minutes), for the acute post-match response.</summary>
    public List<(int Day, int Minutes)> Matches { get; } = [];

    /// <summary>Slowly drifting day-to-day mood state (AR(1)), shared by all wellness items.</summary>
    public double MoodState { get; set; }

    public string Key => Entry.Key;
    public PositionProfile Profile => PositionalPriors.ByPosition[Entry.Position];

    public DayStatus StatusOn(int day)
    {
        if (day < JoinDay)
        {
            return DayStatus.NotJoined;
        }
        foreach (var injury in Injuries)
        {
            var status = injury.StatusOn(day);
            if (status != DayStatus.Available)
            {
                return status;
            }
        }
        return DayStatus.Available;
    }

    public InjuryPlan? InjuryCovering(int day) =>
        Injuries.FirstOrDefault(i => i.StatusOn(day) != DayStatus.Available);

    /// <summary>Consent state on a date = the latest decision recorded on or before that date.</summary>
    public bool HasConsent(ConsentType type, DateOnly date)
    {
        var endOfDay = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        var latest = Consents
            .Where(c => c.ConsentType == type && c.TimestampUtc <= endOfDay)
            .OrderBy(c => c.TimestampUtc)
            .LastOrDefault();
        return latest?.Granted == true;
    }
}

/// <summary>Who played how long in one match. Unused substitutes are in the squad with 0 minutes.</summary>
internal sealed class MatchSheet
{
    public Dictionary<AthleteSim, int> Minutes { get; } = [];

    public int MinutesFor(AthleteSim sim) => Minutes.TryGetValue(sim, out int minutes) ? minutes : 0;
}
