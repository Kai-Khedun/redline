using Redline.Analytics;
using Redline.Analytics.Readiness;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Seeder.Generation;

/// <summary>Inputs to the generator. The same settings always produce the same dataset.</summary>
/// <param name="Seed">Random seed (default 2026).</param>
/// <param name="Weeks">Length of the block in weeks (default 20).</param>
/// <param name="AsOf">The demo's "today": must be a Wednesday (the congested-week midweek fixture).</param>
internal sealed record GeneratorSettings(int Seed, int Weeks, DateOnly AsOf)
{
    public static readonly DateOnly DefaultAsOf = new(2026, 12, 9);

    public static GeneratorSettings Default => new(2026, 20, DefaultAsOf);

    public int DayCount => Weeks * 7;

    public DateOnly FirstDate => AsOf.AddDays(-(DayCount - 1));

    public void Validate()
    {
        if (AsOf.DayOfWeek != DayOfWeek.Wednesday)
        {
            throw new ArgumentException($"--as-of must be a Wednesday (the storylines end on a midweek fixture); got {AsOf:yyyy-MM-dd} ({AsOf.DayOfWeek}).");
        }
        if (Weeks is < 18 or > 40)
        {
            throw new ArgumentException($"--weeks must be between 18 and 40 so every storyline fits; got {Weeks}.");
        }
    }
}

/// <summary>The whole generated world, in memory, before it is written to the database.</summary>
internal sealed class SeedDataset
{
    public required GeneratorSettings Settings { get; init; }
    public required Club Club { get; init; }
    public required Squad Squad { get; init; }

    public DateOnly FirstDate => Settings.FirstDate;
    public DateOnly AsOfDate => Settings.AsOf;

    public List<Athlete> Athletes { get; } = [];
    public Dictionary<string, Athlete> AthletesByKey { get; } = [];
    public List<Guardian> Guardians { get; } = [];
    public List<ConsentRecord> ConsentRecords { get; } = [];
    public List<GrowthMeasurement> GrowthMeasurements { get; } = [];
    public List<OnboardingProgress> OnboardingProgress { get; } = [];
    public List<Device> Devices { get; } = [];
    public List<BaselineTest> BaselineTests { get; } = [];
    public List<Session> Sessions { get; } = [];
    public List<SessionParticipation> Participations { get; } = [];
    public List<GpsSummary> GpsSummaries { get; } = [];
    public List<WellnessEntry> WellnessEntries { get; } = [];
    public List<HrvReading> HrvReadings { get; } = [];
    public List<CmjTest> CmjTests { get; } = [];
    public List<Injury> Injuries { get; } = [];
    public List<RtpCase> RtpCases { get; } = [];
    public List<RtpCriterion> RtpCriteria { get; } = [];
    public List<ThresholdConfig> ThresholdConfigs { get; } = [];
    public List<PlannedSession> PlannedSessions { get; } = [];

    /// <summary>Generator diagnostic (not written to the database): fitness–fatigue balance on each athlete's first morning.</summary>
    public Dictionary<string, double> FatigueBalanceOnJoinMorning { get; } = [];

    public SeedRun CreateSeedRun(DateTime seededAtUtc) => new()
    {
        Seed = Settings.Seed,
        Weeks = Settings.Weeks,
        FirstDate = FirstDate,
        AsOfDate = AsOfDate,
        GeneratorVersion = SeasonGenerator.Version,
        SeededAtUtc = seededAtUtc,
        IsSynthetic = true,
    };

    private Func<Session, double?>? _sessionMedianRpe;

    /// <summary>
    /// Runs the real analytics engine for one athlete on <paramref name="asOf"/> (default: the as-of date).
    /// Consent is always checked on the demo's "today" (<see cref="AsOfDate"/>), as the API will do.
    /// </summary>
    public AthleteDaySnapshot Analyse(Athlete athlete, DateOnly? asOf = null, AnalyticsConfig? config = null)
    {
        DateOnly day = asOf ?? AsOfDate;
        _sessionMedianRpe ??= AnalyticsInputMapper.SessionMedianRpeLookup(Participations, ConsentRecords, AsOfDate);
        var input = AnalyticsInputMapper.ForAthlete(
            athlete,
            Participations.Where(p => p.Athlete == athlete),
            WellnessEntries.Where(w => w.Athlete == athlete),
            HrvReadings.Where(h => h.Athlete == athlete),
            CmjTests.Where(c => c.Athlete == athlete),
            BaselineTests.Where(b => b.Athlete == athlete),
            ConsentRecords.Where(c => c.Athlete == athlete),
            day,
            consentCheckedOn: AsOfDate,
            _sessionMedianRpe);
        return AthleteDay.Analyse(input, day, config ?? AnalyticsConfig.Default);
    }

    /// <summary>
    /// Daily sRPE load per date for one athlete (rest days are 0; days before joining are absent).
    /// REPORT/TEST HELPER ONLY: a participation with a missing RPE adds nothing here, so it reads as 0.
    /// The Phase 2 engine must treat those days as missing, never as zero load.
    /// </summary>
    public SortedDictionary<DateOnly, int> DailyLoads(Athlete athlete)
    {
        var loads = new SortedDictionary<DateOnly, int>();
        for (var date = athlete.JoinedOn > FirstDate ? athlete.JoinedOn : FirstDate; date <= AsOfDate; date = date.AddDays(1))
        {
            loads[date] = 0;
        }
        foreach (var p in Participations.Where(p => p.Athlete == athlete && p.SrpeLoad is not null))
        {
            loads[p.Session.Date] += p.SrpeLoad!.Value;
        }
        return loads;
    }
}
