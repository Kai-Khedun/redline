using Redline.Analytics;
using Redline.Domain;
using Redline.Seeder.Model;

namespace Redline.Seeder.Generation;

/// <summary>Generates the deterministic Durban Breakers FC season (brief §7).</summary>
internal static class SeasonGenerator
{
    public const string Version = "1.1.0";

    public static SeedDataset Generate(GeneratorSettings settings)
    {
        settings.Validate();
        return new SeasonBuilder(settings).Build();
    }
}

/// <summary>
/// Simulates the block one day at a time:
///   1. morning: wellness check-in, HRV, weekly CMJ (driven by yesterday's fitness–fatigue state);
///   2. match selection on match days;
///   3. sessions: sRPE and GPS for everyone who trained;
///   4. the fitness–fatigue model absorbs the day's load (rest day = 0).
/// Storylines are applied as explicit overrides (see <see cref="StorylinePlan"/>).
/// </summary>
internal sealed class SeasonBuilder
{
    private const double RpeMissingChance = 0.03;
    private const double HrvGivenWellnessChance = 0.88;
    private const double CmjComplianceChance = 0.90;
    private const double SleepHoursReportedChance = 0.80;
    private const string ConsentVersion = "2026.2";

    // Wellness item order everywhere: Fatigue, Sleep, Soreness, Stress, Mood.
    /// <summary>How strongly each item drops per unit of fatigue balance (scale points). Soreness and fatigue react most.</summary>
    private static readonly double[] FatigueSensitivity = [1.1, 0.35, 1.4, 0.25, 0.45];
    /// <summary>How much each item follows the shared day-to-day mood state.</summary>
    private static readonly double[] MoodWeight = [0.6, 0.5, 0.3, 0.8, 1.0];

    private readonly GeneratorSettings _settings;
    private readonly FixtureCalendar _calendar;
    private readonly StorylinePlan _story;
    private readonly SeedDataset _data;
    private readonly List<AthleteSim> _sims = [];
    private readonly int _asOf;
    private MatchSheet? _lastMatch;

    public SeasonBuilder(GeneratorSettings settings)
    {
        _settings = settings;
        _asOf = settings.DayCount - 1;
        _calendar = new FixtureCalendar(settings.FirstDate, settings.DayCount);
        _story = new StorylinePlan(_asOf);

        var club = new Club { Name = Roster.ClubName, Crest = "crest-durban-breakers", Sport = Sport.Football };
        var squad = new Squad { Club = club, Name = Roster.SquadName, Season = Roster.Season };
        _data = new SeedDataset { Settings = settings, Club = club, Squad = squad };
    }

    public SeedDataset Build()
    {
        CreateAthletes();
        for (int day = 0; day < _settings.DayCount; day++)
        {
            SimulateDay(_calendar.Days[day]);
        }
        CreateInjuryRecords();
        SetCurrentAvailability();
        CreateThresholds();
        CreatePlannedWeek();
        return _data;
    }

    private DateOnly DateOf(int day) => _settings.FirstDate.AddDays(day);

    private static DateTime Utc(DateOnly date, int hour, int minute = 0) =>
        date.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Utc);

    // ------------------------------------------------------------------ Athletes, consent, onboarding, baselines

    private void CreateAthletes()
    {
        DateOnly preseason = _settings.FirstDate.AddDays(-12);

        for (int index = 0; index < Roster.Players.Count; index++)
        {
            var entry = Roster.Players[index];
            var traits = AthleteTraits.Sample(entry, SeededRandom.For(_settings.Seed, 1, index));
            bool isKayden = entry.Key == Roster.Kayden;
            int joinDay = isKayden ? _story.KaydenJoinDay : 0;

            var athlete = new Athlete
            {
                Squad = _data.Squad,
                FirstName = entry.FirstName,
                LastName = entry.LastName,
                Position = entry.Position,
                PositionLabel = entry.Label,
                DateOfBirth = entry.DateOfBirth,
                DominantFoot = entry.Foot,
                HeightCm = entry.HeightCm,
                MassKg = entry.MassKg,
                ShirtNumber = entry.Shirt,
                Status = AvailabilityStatus.Available,
                JoinedOn = isKayden ? DateOf(joinDay) : _settings.FirstDate.AddDays(-45),
                IsSynthetic = true,
            };

            var sim = new AthleteSim
            {
                Entry = entry,
                Athlete = athlete,
                Traits = traits,
                Rng = SeededRandom.For(_settings.Seed, 2, index),
                Model = new FitnessFatigueModel(traits.TypicalDailyLoadAu),
                JoinDay = joinDay,
                Injuries = [.. _story.Injuries.Where(i => i.AthleteKey == entry.Key)],
            };
            _sims.Add(sim);
            _data.Athletes.Add(athlete);
            _data.AthletesByKey[entry.Key] = athlete;

            if (isKayden)
            {
                CreateKaydenOnboarding(sim);
            }
            else
            {
                CreateAdultOnboarding(sim, index, preseason);
            }
        }

        // Two spare vests, not paired (device pairing in onboarding picks from these).
        for (int spare = 1; spare <= 2; spare++)
        {
            _data.Devices.Add(new Device { Serial = $"DBFC-VEST-{Roster.Players.Count + spare + 1:000}", Type = DeviceType.GpsVest });
        }
    }

    private void CreateAdultOnboarding(AthleteSim sim, int index, DateOnly preseason)
    {
        DateTime consentTime = Utc(preseason, 8, index);
        AddConsent(sim, ConsentType.GpsPerformance, true, consentTime);
        AddConsent(sim, ConsentType.HealthMedical, true, consentTime);
        // Dylan declined HRV & wellness: data minimisation means none is generated for him at all.
        AddConsent(sim, ConsentType.HrvWellness, sim.Key != Roster.Dylan, consentTime);
        AddConsent(sim, ConsentType.ExternalSharing, index % 2 == 0, consentTime);
        AddConsent(sim, ConsentType.Research, sim.Key == Roster.Jason || index % 3 != 0, consentTime);
        if (sim.Key == Roster.Jason)
        {
            // Withdrawal is a new row; the original grant stays in the history.
            AddConsent(sim, ConsentType.Research, false, Utc(DateOf(_asOf - 69), 19, 12));
        }

        foreach (OnboardingStep step in Enum.GetValues<OnboardingStep>())
        {
            _data.OnboardingProgress.Add(new OnboardingProgress
            {
                Athlete = sim.Athlete,
                Step = step,
                State = step == OnboardingStep.GuardianConsent ? OnboardingState.NotRequired : OnboardingState.Complete,
                UpdatedUtc = Utc(preseason, 9, index),
            });
        }

        AddVest(sim, index, Utc(preseason, 10, index));
        AddBaselineTests(sim, preseason.AddDays(2), includeIft: true);
    }

    /// <summary>Storyline 4: under-18 academy call-up. A guardian consents before any data is collected.</summary>
    private void CreateKaydenOnboarding(AthleteSim sim)
    {
        DateOnly consentDate = DateOf(_story.KaydenGuardianConsentDay);
        DateOnly joinDate = DateOf(sim.JoinDay);

        var guardian = new Guardian
        {
            Athlete = sim.Athlete,
            Name = "Nadia Moodley",
            Email = "guardian.kayden@example.com",
            Relationship = "Mother",
        };
        _data.Guardians.Add(guardian);

        DateTime guardianTime = Utc(consentDate, 17, 40);
        AddConsent(sim, ConsentType.GpsPerformance, true, guardianTime, guardian: guardian);
        AddConsent(sim, ConsentType.HealthMedical, true, guardianTime, guardian: guardian);
        AddConsent(sim, ConsentType.HrvWellness, true, guardianTime, guardian: guardian);
        AddConsent(sim, ConsentType.ExternalSharing, false, guardianTime, guardian: guardian);
        AddConsent(sim, ConsentType.Research, false, guardianTime, guardian: guardian);

        void Step(OnboardingStep step, OnboardingState state, DateTime when) =>
            _data.OnboardingProgress.Add(new OnboardingProgress { Athlete = sim.Athlete, Step = step, State = state, UpdatedUtc = when });

        Step(OnboardingStep.Welcome, OnboardingState.Complete, Utc(consentDate, 15, 2));
        Step(OnboardingStep.Consent, OnboardingState.Complete, Utc(consentDate, 15, 9));
        Step(OnboardingStep.GuardianConsent, OnboardingState.Complete, guardianTime);
        Step(OnboardingStep.Profile, OnboardingState.Complete, Utc(consentDate, 18, 5));
        Step(OnboardingStep.HealthScreen, OnboardingState.Complete, Utc(joinDate, 7, 50));
        Step(OnboardingStep.BaselineTests, OnboardingState.InProgress, Utc(joinDate, 9, 30));
        Step(OnboardingStep.DevicePairing, OnboardingState.Complete, Utc(joinDate, 8, 15));
        Step(OnboardingStep.CheckinSetup, OnboardingState.Complete, Utc(joinDate, 8, 20));
        Step(OnboardingStep.CardMint, OnboardingState.NotStarted, Utc(joinDate, 8, 20));

        AddVest(sim, Roster.Players.Count, Utc(joinDate, 8, 15)); // a new vest, issued on his first day
        AddBaselineTests(sim, joinDate, includeIft: false);
        _data.BaselineTests.Add(new BaselineTest
        {
            Athlete = sim.Athlete,
            TestType = BaselineTestType.Ift3015,
            Value = null,
            Unit = "km/h",
            TestedOn = DateOf(_asOf).AddDays(2),
            State = BaselineTestState.Scheduled,
            Notes = "Booked with the academy S&C coach.",
        });

        // Growth tracker: academy measurements every ~4 months (≈ 3 cm/yr, not in the rapid-growth range).
        (int daysBefore, double heightCm)[] growth = [(395, 176.0), (275, 177.1), (152, 178.2), (30, 179.1)];
        foreach (var (daysBefore, heightCm) in growth)
        {
            _data.GrowthMeasurements.Add(new GrowthMeasurement
            {
                Athlete = sim.Athlete,
                Date = joinDate.AddDays(-daysBefore),
                StandingHeightCm = heightCm,
                Source = "Academy records, imported after guardian consent",
                RecordedUtc = Utc(joinDate, 9, 0),
            });
        }
    }

    private void AddConsent(AthleteSim sim, ConsentType type, bool granted, DateTime when, Guardian? guardian = null)
    {
        var record = new ConsentRecord
        {
            Athlete = sim.Athlete,
            ConsentType = type,
            Granted = granted,
            Version = ConsentVersion,
            TimestampUtc = when,
            GivenBy = guardian is null ? ConsentGivenBy.Self : ConsentGivenBy.Guardian,
            Guardian = guardian,
        };
        sim.Consents.Add(record);
        _data.ConsentRecords.Add(record);
    }

    private void AddVest(AthleteSim sim, int index, DateTime pairedUtc) =>
        _data.Devices.Add(new Device
        {
            Serial = $"DBFC-VEST-{index + 1:000}",
            Type = DeviceType.GpsVest,
            Athlete = sim.Athlete,
            PairedUtc = pairedUtc,
        });

    private void AddBaselineTests(AthleteSim sim, DateOnly testedOn, bool includeIft)
    {
        var rng = sim.Rng;
        var t = sim.Traits;
        bool gk = sim.Entry.Position == Position.GK;

        void Add(BaselineTestType type, double value, string unit) =>
            _data.BaselineTests.Add(new BaselineTest
            {
                Athlete = sim.Athlete,
                TestType = type,
                Value = value,
                Unit = unit,
                TestedOn = testedOn,
                State = BaselineTestState.Completed,
            });

        Add(BaselineTestType.Cmj, Math.Round(t.CmjBaseCm * rng.Normal(1, 0.02), 1), "cm");
        // Faster athletes (higher MSS) have faster split times; photocell, standing start.
        Add(BaselineTestType.Sprint10, Math.Round(1.68 + (9.0 - t.MaxSprintSpeedMs) * 0.12 + rng.Normal(0, 0.03), 2), "s");
        Add(BaselineTestType.Sprint30, Math.Round(4.08 + (9.0 - t.MaxSprintSpeedMs) * 0.30 + rng.Normal(0, 0.04), 2), "s");
        Add(BaselineTestType.MaxSpeed, Math.Round(t.MaxSprintSpeedMs, 2), "m/s");
        if (includeIft)
        {
            // V_IFT is the last completed 0.5 km/h stage. Elite values ~19–21 km/h are [UNVERIFIED] (notes §6).
            double vIft = rng.Normal(gk ? 17.8 : 19.6, gk ? 0.6 : 0.7);
            Add(BaselineTestType.Ift3015, Math.Round(vIft * 2, MidpointRounding.AwayFromZero) / 2, "km/h");
        }
        if (sim.HasConsent(ConsentType.HrvWellness, testedOn))
        {
            Add(BaselineTestType.RestingHr, Math.Round(t.RestingHrBase), "bpm");
            Add(BaselineTestType.MorningHrv, Math.Round(Math.Exp(t.LnRmssdBase), 1), "ms");
        }
    }

    // ------------------------------------------------------------------ The daily loop

    private void SimulateDay(DayInfo day)
    {
        foreach (var sim in _sims)
        {
            Morning(sim, day);
        }

        MatchSheet? sheet = day.IsMatch ? SelectMatchSheet(day) : null;
        var teamSessions = new Dictionary<string, Session>();

        foreach (var sim in _sims)
        {
            double loadAu = Train(sim, day, sheet, teamSessions);
            // Before joining, the athlete trained elsewhere (academy): keep the model at its steady state
            // instead of letting it "detrain" on days with no data (Phase 1 review).
            if (day.Index >= sim.JoinDay)
            {
                sim.Model.Advance(loadAu);
            }
        }

        if (sheet is not null)
        {
            _lastMatch = sheet;
        }
    }

    // ------------------------------------------------------------------ Morning: wellness, HRV, CMJ

    private void Morning(AthleteSim sim, DayInfo day)
    {
        if (day.Index < sim.JoinDay)
        {
            return;
        }
        var rng = sim.Rng;
        var t = sim.Traits;
        if (day.Index == sim.JoinDay)
        {
            _data.FatigueBalanceOnJoinMorning[sim.Key] = sim.Model.FatigueBalance;
        }
        double postMatch = PostMatchResponse(sim, day.Index);
        var effect = (_story.Morning(sim.Key, day.Index) ?? new MorningEffect()).Plus(PostMatchMorningEffect.Scale(postMatch));
        double fatigue = Math.Clamp(sim.Model.FatigueBalance, -0.3, 1.5);
        sim.MoodState = 0.6 * sim.MoodState + rng.Normal(0, 0.25);

        if (sim.HasConsent(ConsentType.HrvWellness, day.Date))
        {
            bool quietDay = day.Date.DayOfWeek == DayOfWeek.Sunday || day.Code == MatchDayCode.MDPlus2;
            double compliance = _story.WellnessComplianceOverride(sim.Key, day.Index)
                ?? t.CheckInCompliance - (quietDay ? 0.10 : 0.0);

            if (rng.Chance(compliance))
            {
                AddWellness(sim, day, fatigue, effect);
                double hrvChance = _story.WellnessComplianceOverride(sim.Key, day.Index) is not null ? 1.0 : HrvGivenWellnessChance;
                if (rng.Chance(hrvChance))
                {
                    AddHrv(sim, day, fatigue, effect);
                }
            }
        }

        if (day.Code == MatchDayCode.MDMinus2 && sim.HasConsent(ConsentType.GpsPerformance, day.Date))
        {
            MaybeAddCmj(sim, day, fatigue, postMatch);
        }
    }

    /// <summary>Full-strength acute response the morning after 90 min (scale points, ln units, bpm).</summary>
    private static readonly MorningEffect PostMatchMorningEffect =
        new(Fatigue: -0.5, Soreness: -0.7, Mood: -0.1, LnRmssd: -0.03, RestingHr: 1.5);

    /// <summary>CMJ height drop at full post-match response strength (5%).</summary>
    private const double PostMatchCmjDrop = 0.05;

    /// <summary>
    /// Acute post-match response, 0 = none. Match-related fatigue markers (soreness, perceived fatigue, CMJ) are
    /// altered after a match and recover over ~72 h (Silva et al. 2018, Sports Med 48:539–583), so the effect is
    /// 1.0 / 0.55 / 0.2 at 24 / 48 / 72 h. It scales with minutes played (÷ 90) and doubles for an unaccustomed
    /// player: one with no match minutes in the previous 4 weeks (fading to ×1 at ≥ 270 min). The slower
    /// fitness–fatigue model alone under-reacts to a single match (time constant 7 days).
    /// </summary>
    private static double PostMatchResponse(AthleteSim sim, int day)
    {
        var last = sim.Matches.LastOrDefault(m => m.Day < day);
        int daysAfter = day - last.Day;
        if (last.Minutes == 0 || daysAfter is < 1 or > 3)
        {
            return 0;
        }
        double[] byDaysAfter = [1.0, 0.55, 0.2];
        int minutesBefore = sim.Matches.Where(m => m.Day < last.Day && m.Day >= last.Day - 28).Sum(m => m.Minutes);
        double unaccustomed = 1 + Math.Clamp(1 - minutesBefore / 270.0, 0, 1);
        return byDaysAfter[daysAfter - 1] * (last.Minutes / 90.0) * unaccustomed;
    }

    private void AddWellness(AthleteSim sim, DayInfo day, double fatigue, MorningEffect effect)
    {
        var rng = sim.Rng;
        var t = sim.Traits;
        double[] storyDelta = [effect.Fatigue, effect.Sleep, effect.Soreness, effect.Stress, effect.Mood];
        bool answersAllThrees = t.AlwaysAnswersThree && rng.Chance(0.94);

        var items = new int[5];
        for (int i = 0; i < 5; i++)
        {
            double raw = t.WellnessBase[i]
                + MoodWeight[i] * sim.MoodState
                - FatigueSensitivity[i] * fatigue
                + storyDelta[i]
                + rng.Normal(0, t.WellnessNoiseSd);
            items[i] = answersAllThrees ? 3 : Math.Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero), 1, 5);
        }

        double? sleepHours = null;
        if (rng.Chance(SleepHoursReportedChance))
        {
            double hours = t.SleepHoursBase + 0.4 * (items[1] - 3.5) + effect.SleepHours + rng.Normal(0, 0.4);
            sleepHours = Math.Round(Math.Clamp(hours, 3.0, 11.0), 1);
        }

        _data.WellnessEntries.Add(new WellnessEntry
        {
            Athlete = sim.Athlete,
            Date = day.Date,
            Fatigue = items[0],
            Sleep = items[1],
            Soreness = items[2],
            Stress = items[3],
            Mood = items[4],
            SleepHours = sleepHours,
        });
    }

    private void AddHrv(AthleteSim sim, DayInfo day, double fatigue, MorningEffect effect)
    {
        var rng = sim.Rng;
        var t = sim.Traits;
        double lnRmssd = t.LnRmssdBase - 0.12 * fatigue + effect.LnRmssd + rng.Normal(0, t.LnRmssdNoiseSd);
        double rmssdMs = Math.Round(Math.Exp(lnRmssd), 1);
        int restingHr = (int)Math.Round(t.RestingHrBase + 4 * fatigue + effect.RestingHr + rng.Normal(0, 1.8));

        _data.HrvReadings.Add(new HrvReading
        {
            Athlete = sim.Athlete,
            Date = day.Date,
            RmssdMs = rmssdMs,
            LnRmssd = Math.Log(rmssdMs), // mirrors the database-computed column
            RestingHr = restingHr,
        });
    }

    private void MaybeAddCmj(AthleteSim sim, DayInfo day, double fatigue, double postMatch)
    {
        var rng = sim.Rng;
        var t = sim.Traits;
        var status = sim.StatusOn(day.Index);
        double heightCm;

        if (sim.Key == Roster.Liam && _story.LiamCmjShareOfBaseline(day.Index) is double share)
        {
            heightCm = t.CmjBaseCm * share * rng.Normal(1, 0.01);
        }
        else
        {
            if (status is DayStatus.Injured or DayStatus.RehabControl || (sim.Key == Roster.Liam && status != DayStatus.Available))
            {
                return;
            }
            if (sim.Key == Roster.Kayden && day.Index < _story.KaydenFirstMonitoringCmjDay)
            {
                return;
            }
            if (!rng.Chance(CmjComplianceChance))
            {
                return;
            }
            // Jump height dips with accumulated fatigue and 24–48 h after a match; ~2.5% day-to-day noise
            // (typical error of CMJ height). The stored value is the session's mean of the best 2 of 3 trials.
            heightCm = t.CmjBaseCm * (1 - 0.05 * Math.Max(fatigue, 0)) * (1 - PostMatchCmjDrop * postMatch)
                * _story.CmjFactor(sim.Key, day.Index) * rng.Normal(1, 0.025);
        }

        double timeToTakeOffS = t.TimeToTakeOffS * (1 + 0.06 * Math.Max(fatigue, 0)) * rng.Normal(1, 0.03);
        heightCm = Math.Round(heightCm, 1);
        _data.CmjTests.Add(new CmjTest
        {
            Athlete = sim.Athlete,
            Date = day.Date,
            JumpHeightCm = heightCm,
            RsiMod = Math.Round(heightCm / 100.0 / timeToTakeOffS, 3),
        });
    }

    // ------------------------------------------------------------------ Match selection

    private MatchSheet SelectMatchSheet(DayInfo day)
    {
        var rng = SeededRandom.For(_settings.Seed, 3, day.Index);
        int matchMinutes = 92 + rng.Int(0, 6); // 90 + stoppage time
        var pool = _sims
            .Where(s => s.Entry.InMatchdayPool && s.StatusOn(day.Index) == DayStatus.Available)
            .ToList();
        var forced = pool
            .Select(s => (Sim: s, Role: _story.ForcedRole(s.Key, day.Index)))
            .Where(x => x.Role is not null)
            .ToDictionary(x => x.Sim, x => x.Role!);

        var starters = new List<AthleteSim>();
        var bench = new List<AthleteSim>();
        foreach (var (position, startersNeeded, benchNeeded) in Roster.Formation)
        {
            var group = pool.Where(s => s.Entry.Position == position).OrderBy(s => s.Entry.DepthRank).ToList();
            var forcedStarters = group.Where(s => forced.TryGetValue(s, out var r) && r.Role == MatchRole.Starter).ToList();
            var forcedBench = group.Where(s => forced.TryGetValue(s, out var r) && r.Role == MatchRole.UnusedSub).ToList();
            var free = group.Except(forcedStarters).Except(forcedBench).ToList();

            var groupStarters = forcedStarters.Concat(free).Take(startersNeeded).ToList();
            // Light rotation in congested weeks: rest the lowest-ranked free starter in midfield and on the wings.
            if (day.IsMidweekMatch && position is Position.CM or Position.W)
            {
                var rested = groupStarters.LastOrDefault(free.Contains);
                var fresh = free.Except(groupStarters).FirstOrDefault();
                if (rested is not null && fresh is not null)
                {
                    groupStarters.Remove(rested);
                    groupStarters.Add(fresh);
                }
            }
            if (groupStarters.Count < startersNeeded)
            {
                throw new InvalidOperationException($"Not enough available {position} players on {day.Date:yyyy-MM-dd}.");
            }

            var remaining = free.Except(groupStarters).OrderBy(s => s.Entry.DepthRank);
            starters.AddRange(groupStarters);
            bench.AddRange(forcedBench.Concat(remaining).Take(Math.Max(benchNeeded, forcedBench.Count)));
        }

        var sheet = new MatchSheet();
        foreach (var starter in starters)
        {
            sheet.Minutes[starter] = forced.TryGetValue(starter, out var role) ? role.Minutes : matchMinutes;
        }
        foreach (var sub in bench)
        {
            sheet.Minutes[sub] = 0;
        }

        // 3–5 substitutions. Attackers and midfielders are replaced more often than defenders.
        int substitutions = rng.Int(3, 6);
        var subsIn = bench
            .Where(s => s.Entry.Position != Position.GK && !forced.ContainsKey(s))
            .OrderBy(_ => rng.NextDouble())
            .Take(substitutions)
            .ToList();
        var canComeOff = starters
            .Where(s => s.Entry.Position != Position.GK && !forced.ContainsKey(s))
            .OrderBy(s => rng.NextDouble() * (s.Entry.Position is Position.CB or Position.FB ? 2.0 : 1.0))
            .ToList();
        foreach (var sub in subsIn)
        {
            var off = canComeOff.FirstOrDefault(s => s.Entry.Position == sub.Entry.Position) ?? canComeOff.FirstOrDefault();
            if (off is null)
            {
                break;
            }
            canComeOff.Remove(off);
            int minuteOn = rng.Int(58, 86);
            sheet.Minutes[off] = minuteOn;
            sheet.Minutes[sub] = matchMinutes - minuteOn;
        }
        return sheet;
    }

    // ------------------------------------------------------------------ Sessions and load

    /// <summary>Creates today's sessions for one athlete and returns the day's true load (AU) for the model.</summary>
    private double Train(AthleteSim sim, DayInfo day, MatchSheet? sheet, Dictionary<string, Session> teamSessions)
    {
        var status = sim.StatusOn(day.Index);
        switch (status)
        {
            case DayStatus.NotJoined:
                return 0;
            case DayStatus.Injured or DayStatus.RehabControl:
                return Rehab(sim, day, status);
        }

        switch (day.Code)
        {
            case MatchDayCode.MDPlus2:
                return 0; // day off: rest day load is 0, not missing
            case MatchDayCode.MD:
                return sheet is null ? 0 : Match(sim, day, sheet.MinutesFor(sim), teamSessions);
            case MatchDayCode.MDPlus1:
                {
                    bool playedEnough = (_lastMatch?.MinutesFor(sim) ?? 0) >= 45;
                    bool topUp = !playedEnough || status != DayStatus.Available;
                    return TeamSession(sim, day, status, topUp ? SessionTemplates.TopUp : SessionTemplates.Recovery, teamSessions);
                }
            default:
                return TeamSession(sim, day, status, SessionTemplates.ForTrainingDay(day.Code), teamSessions);
        }
    }

    private double TeamSession(AthleteSim sim, DayInfo day, DayStatus status, SessionTemplate template, Dictionary<string, Session> teamSessions)
    {
        var rng = sim.Rng;
        var over = _story.Training(sim.Key, day.Index, day.Code) ?? new TrainingOverride();
        bool modified = status == DayStatus.ReturnToParticipation; // modified training: shorter, capped intensity

        double durationFactor = over.DurationFactor * (modified ? 0.85 : 1.0);
        int durationMin = over.FixedDurationMin
            ?? Math.Max(10, (int)Math.Round((template.DurationMin + rng.Normal(0, 3)) * durationFactor));
        var injury = sim.Injuries.FirstOrDefault(i => i.InjuryDay == day.Index);
        if (injury is not null)
        {
            durationMin = Math.Min(durationMin, injury.MinuteOfInjury); // left the session injured
        }

        int rpe = over.FixedRpe ?? Math.Clamp(SampleRpe(sim, template.RpeMean) + over.RpeShift, 1, 10);

        if (!teamSessions.TryGetValue(template.Key, out var session))
        {
            session = new Session
            {
                Squad = _data.Squad,
                Date = day.Date,
                Type = template.Type,
                MatchDayCode = template.Code,
                Title = template.Title,
                PlannedDurationMin = template.DurationMin,
            };
            teamSessions[template.Key] = session;
            _data.Sessions.Add(session);
        }

        double durationRatio = durationMin / (double)template.DurationMin;
        double maxSpeedShare = over.MaxSpeedShareOfMss ?? template.MaxSpeedShareOfMss;
        AddTrainingGps(sim, session, day,
            totalDistanceShare: template.TotalDistanceShare * durationRatio,
            hsrShare: (over.HsrShare ?? template.HsrShare) * (modified ? 0.75 : 1.0) * durationRatio,
            sprintShare: template.SprintShare * (modified ? 0.6 : 1.0) * durationRatio,
            accelShare: template.AccelShare * durationRatio,
            maxSpeedShareOfMss: modified ? Math.Min(maxSpeedShare, 0.90) : maxSpeedShare);

        AddParticipation(sim, session, day, durationMin, rpe);
        return rpe * durationMin;
    }

    private double Match(AthleteSim sim, DayInfo day, int minutes, Dictionary<string, Session> teamSessions)
    {
        if (minutes <= 0)
        {
            return 0; // unused substitute or not selected
        }
        if (!teamSessions.TryGetValue(SessionTemplates.Match.Key, out var session))
        {
            session = new Session
            {
                Squad = _data.Squad,
                Date = day.Date,
                Type = SessionType.Match,
                MatchDayCode = MatchDayCode.MD,
                Title = $"Match vs {day.Opponent}",
                PlannedDurationMin = 90,
                Opponent = day.Opponent,
            };
            teamSessions[SessionTemplates.Match.Key] = session;
            _data.Sessions.Add(session);
        }

        var forced = _story.ForcedRole(sim.Key, day.Index);
        double rpeMean = minutes >= 75 ? 8.0 : minutes >= 45 ? 7.5 : 6.5;
        int rpe = forced?.Role == MatchRole.Starter ? forced.Rpe : SampleRpe(sim, rpeMean);

        sim.Matches.Add((day.Index, minutes));
        AddMatchGps(sim, session, day, minutes);
        AddParticipation(sim, session, day, minutes, rpe);
        return rpe * minutes;
    }

    /// <summary>Individual rehab (Mon–Sat). Running returns gradually: control before chaos (Taberner et al. 2019).</summary>
    private double Rehab(AthleteSim sim, DayInfo day, DayStatus status)
    {
        if (day.Date.DayOfWeek == DayOfWeek.Sunday)
        {
            return 0;
        }
        var injury = sim.InjuryCovering(day.Index)!;
        double progress = injury.ProgressInStage(day.Index, _asOf);
        bool early = status == DayStatus.Injured;

        int durationMin = early ? 30 : (int)Math.Round(45 + 20 * progress);
        int rpe = early ? 2 : (int)Math.Round(3 + 2 * progress, MidpointRounding.AwayFromZero);

        var session = new Session
        {
            Squad = _data.Squad,
            Date = day.Date,
            Type = SessionType.Rehab,
            MatchDayCode = null,
            Title = "Individual rehab",
            PlannedDurationMin = durationMin,
        };
        _data.Sessions.Add(session);

        bool running = !early && progress >= 0.2;
        if (running)
        {
            var p = sim.Profile;
            var t = sim.Traits;
            double hsrShare = Math.Max(0, progress - 0.3) * 0.6;
            double sprintShare = progress > 0.8 ? 0.15 : 0.0;
            AddGps(sim, session, day,
                totalDistanceM: (1500 + 4500 * progress) * sim.Rng.LogNormalFactor(0.08),
                hsrM: p.HsrDistanceM.Mean * t.HsrMultiplier * hsrShare * sim.Rng.LogNormalFactor(0.2),
                sprintM: p.SprintDistanceM.Mean * t.SprintMultiplier * sprintShare * sim.Rng.LogNormalFactor(0.3),
                accels: (int)Math.Round(p.Accels.Mean * 0.3 * progress),
                decels: (int)Math.Round(p.Decels.Mean * 0.3 * progress),
                maxSpeedMs: t.MaxSprintSpeedMs * (0.55 + 0.33 * progress));
        }

        AddParticipation(sim, session, day, durationMin, rpe);
        return rpe * durationMin;
    }

    /// <summary>CR-10 rating: template mean + athlete offset + fatigue (hard days feel harder) + noise.</summary>
    private static int SampleRpe(AthleteSim sim, double mean)
    {
        double fatigue = Math.Max(sim.Model.FatigueBalance, 0);
        double rpe = mean + sim.Traits.RpeOffset + 0.6 * fatigue + sim.Rng.Normal(0, 0.6);
        return Math.Clamp((int)Math.Round(rpe, MidpointRounding.AwayFromZero), 1, 10);
    }

    private void AddParticipation(AthleteSim sim, Session session, DayInfo day, int durationMin, int rpe)
    {
        bool missing = !_story.IsDataCompleteWindow(sim.Key, day.Index) && sim.Rng.Chance(RpeMissingChance);
        int? reported = missing ? null : rpe;
        _data.Participations.Add(new SessionParticipation
        {
            Session = session,
            Athlete = sim.Athlete,
            DurationMin = durationMin,
            Rpe = reported,
            SrpeLoad = reported * durationMin, // mirrors the database-computed column
        });
    }

    // ------------------------------------------------------------------ GPS

    private void AddMatchGps(AthleteSim sim, Session session, DayInfo day, int minutes)
    {
        var p = sim.Profile;
        var t = sim.Traits;
        var rng = sim.Rng;
        double share = minutes / 90.0; // priors are per 90 min

        double peakKmh = t.TypicalMatchPeakKmh + rng.Normal(0, 0.5);
        if (minutes < 90)
        {
            peakKmh -= rng.Uniform(0, 1.0) * (1 - minutes / 90.0); // fewer chances to hit top speed
        }

        AddGps(sim, session, day,
            totalDistanceM: p.TotalDistanceM.Mean * t.TotalDistanceMultiplier * rng.LogNormalFactor(PositionalPriors.MatchCv(p.TotalDistanceM)) * share,
            hsrM: p.HsrDistanceM.Mean * t.HsrMultiplier * rng.LogNormalFactor(PositionalPriors.MatchCv(p.HsrDistanceM)) * share,
            sprintM: p.SprintDistanceM.Mean * t.SprintMultiplier * rng.LogNormalFactor(PositionalPriors.MatchCv(p.SprintDistanceM)) * share,
            accels: (int)Math.Round(p.Accels.Mean * t.AccelMultiplier * rng.LogNormalFactor(PositionalPriors.MatchCv(p.Accels)) * share),
            decels: (int)Math.Round(p.Decels.Mean * t.DecelMultiplier * rng.LogNormalFactor(PositionalPriors.MatchCv(p.Decels)) * share),
            maxSpeedMs: Math.Min(peakKmh / AnalyticsDefaults.KmhPerMs, t.MaxSprintSpeedMs));
    }

    private void AddTrainingGps(AthleteSim sim, Session session, DayInfo day,
        double totalDistanceShare, double hsrShare, double sprintShare, double accelShare, double maxSpeedShareOfMss)
    {
        var p = sim.Profile;
        var t = sim.Traits;
        var rng = sim.Rng;
        AddGps(sim, session, day,
            totalDistanceM: p.TotalDistanceM.Mean * t.TotalDistanceMultiplier * totalDistanceShare * rng.LogNormalFactor(0.08),
            hsrM: p.HsrDistanceM.Mean * t.HsrMultiplier * hsrShare * rng.LogNormalFactor(0.25),
            sprintM: p.SprintDistanceM.Mean * t.SprintMultiplier * sprintShare * rng.LogNormalFactor(0.40),
            accels: (int)Math.Round(p.Accels.Mean * t.AccelMultiplier * accelShare * rng.LogNormalFactor(0.25)),
            decels: (int)Math.Round(p.Decels.Mean * t.DecelMultiplier * accelShare * rng.LogNormalFactor(0.25)),
            maxSpeedMs: Math.Min(t.MaxSprintSpeedMs * maxSpeedShareOfMss * rng.Normal(1, 0.025), t.MaxSprintSpeedMs * 0.99));
    }

    /// <summary>
    /// Writes one GPS summary, keeping it physically consistent: no HSR without reaching 19.8 km/h, no sprint
    /// distance without reaching 25.2 km/h. A few sessions get signal dropouts (Data Trust panel).
    /// </summary>
    private void AddGps(AthleteSim sim, Session session, DayInfo day,
        double totalDistanceM, double hsrM, double sprintM, int accels, int decels, double maxSpeedMs)
    {
        if (!sim.HasConsent(ConsentType.GpsPerformance, day.Date))
        {
            return;
        }
        var rng = sim.Rng;

        // Round first, so the stored peak speed and the threshold logic always agree.
        maxSpeedMs = Math.Round(maxSpeedMs, 2);
        if (maxSpeedMs <= AnalyticsDefaults.SprintThresholdMs)
        {
            sprintM = 0;
        }
        if (maxSpeedMs <= AnalyticsDefaults.HsrThresholdMs)
        {
            hsrM = 0;
        }

        var quality = DataQuality.Good;
        double roll = rng.NextDouble();
        if (!_story.IsDataCompleteWindow(sim.Key, day.Index))
        {
            if (roll < 0.02)
            {
                quality = DataQuality.Poor; // major dropout: totals undercount
                double lost = rng.Uniform(0.6, 0.9);
                (totalDistanceM, hsrM, sprintM) = (totalDistanceM * lost, hsrM * lost, sprintM * lost);
                (accels, decels) = ((int)(accels * lost), (int)(decels * lost));
            }
            else if (roll < 0.08)
            {
                quality = DataQuality.Fair;
                totalDistanceM *= rng.Uniform(0.95, 1.0);
            }
        }

        totalDistanceM = Math.Round(totalDistanceM, 1);
        hsrM = Math.Round(hsrM, 1);
        sprintM = Math.Round(sprintM, 1);
        if (hsrM + sprintM > totalDistanceM)
        {
            hsrM = Math.Max(0, Math.Round(totalDistanceM - sprintM, 1));
        }

        _data.GpsSummaries.Add(new GpsSummary
        {
            Session = session,
            Athlete = sim.Athlete,
            TotalDistanceM = totalDistanceM,
            HsrDistanceM = hsrM,
            SprintDistanceM = sprintM,
            Accels = Math.Max(0, accels),
            Decels = Math.Max(0, decels),
            MaxSpeedMs = maxSpeedMs,
            PlayerLoad = null, // accelerometer-only metric: never derived from positions
            SampleRateHz = 10,
            MinEffortDurationS = AnalyticsDefaults.HsrMinDwellS,
            SprintMinEffortDurationS = AnalyticsDefaults.SprintMinDwellS,
            AccelMinDurationS = AnalyticsDefaults.AccelMinDurationS,
            HsrThresholdMs = AnalyticsDefaults.HsrThresholdMs,
            SprintThresholdMs = AnalyticsDefaults.SprintThresholdMs,
            AccelThresholdMs2 = AnalyticsDefaults.AccelThresholdMs2,
            DecelThresholdMs2 = AnalyticsDefaults.DecelThresholdMs2,
            DataQuality = quality,
        });
    }

    // ------------------------------------------------------------------ After the loop

    private void CreateInjuryRecords()
    {
        foreach (var plan in _story.Injuries)
        {
            var sim = _sims.Single(s => s.Key == plan.AthleteKey);
            var injury = new Injury
            {
                Athlete = sim.Athlete,
                DateOfInjury = DateOf(plan.InjuryDay),
                BodyRegion = plan.BodyRegion,
                Type = plan.Type,
                Severity = plan.Severity,
                Mechanism = plan.Mechanism,
                ExpectedReturn = DateOf(plan.InjuryDay + plan.ExpectedDays),
                ReturnedOn = plan.ReturnDay is int back ? DateOf(back) : null,
                Notes = plan.Notes,
            };
            _data.Injuries.Add(injury);

            RtpCase rtp;
            if (plan.ReturnDay is int returnDay)
            {
                DateOnly signOff = DateOf(returnDay);
                rtp = new RtpCase
                {
                    Injury = injury,
                    Stage = RtpStage.ReturnToPerformance,
                    StageEnteredOn = signOff,
                    PhysioSignOffBy = "Lead Physiotherapist (demo)",
                    PhysioSignOffUtc = Utc(signOff, 10, 0),
                    PerformanceSignOffBy = "Head of Performance (demo)",
                    PerformanceSignOffUtc = Utc(signOff, 10, 30),
                };
            }
            else
            {
                var (stage, fromDay) = plan.Phases.Last(p => p.FromDay <= _asOf);
                rtp = new RtpCase { Injury = injury, Stage = stage, StageEnteredOn = DateOf(fromDay) };
            }
            _data.RtpCases.Add(rtp);

            // Staff-set criteria (brief §4.7). Live values are computed on read, so none are stored here.
            var criteria = plan.AthleteKey == Roster.Mandla
                ? new[] { (RtpMetric.MaxSpeedPctOfBaselineMss, 90.0), (RtpMetric.ChronicLoadPctOfPreInjury, 80.0) }
                : [(RtpMetric.MaxSpeedPctOfBaselineMss, 90.0), (RtpMetric.CmjPctOfBaseline, 95.0),
                   (RtpMetric.ChronicLoadPctOfPreInjury, 80.0), (RtpMetric.HsrPctOfMatchDemand, 85.0)];
            foreach (var (metric, target) in criteria)
            {
                _data.RtpCriteria.Add(new RtpCriterion
                {
                    RtpCase = rtp,
                    Metric = metric,
                    Operator = CriterionOperator.GreaterOrEqual,
                    Target = target,
                });
            }
        }
    }

    private void SetCurrentAvailability()
    {
        foreach (var sim in _sims)
        {
            sim.Athlete.Status = sim.StatusOn(_asOf) switch
            {
                DayStatus.Injured or DayStatus.RehabControl => AvailabilityStatus.Unavailable,
                DayStatus.ReturnToParticipation or DayStatus.ReturnToSport => AvailabilityStatus.Modified,
                _ => AvailabilityStatus.Available,
            };
        }
    }

    private void CreateThresholds()
    {
        foreach (var threshold in AnalyticsDefaults.All)
        {
            _data.ThresholdConfigs.Add(new ThresholdConfig { Squad = _data.Squad, Key = threshold.Key, Value = threshold.Value });
        }
    }

    /// <summary>The default plan for the next 7 days, which the What-If planner starts from (next match: Saturday).</summary>
    private void CreatePlannedWeek()
    {
        DateOnly asOf = DateOf(_asOf);
        double squadHsrPer90 = Roster.Players
            .Where(p => p.Position != Position.GK)
            .Average(p => PositionalPriors.ByPosition[p.Position].HsrDistanceM.Mean);

        for (int i = 1; i <= 7; i++)
        {
            DateOnly date = asOf.AddDays(i);
            int daysToSaturday = ((int)DayOfWeek.Saturday - (int)date.DayOfWeek + 7) % 7;
            bool dayAfterMatch = i == 1 || date.AddDays(-1).DayOfWeek == DayOfWeek.Saturday;

            SessionTemplate template = daysToSaturday switch
            {
                0 => SessionTemplates.Match,
                _ when dayAfterMatch => SessionTemplates.Recovery,
                1 => SessionTemplates.MdMinus1,
                2 => SessionTemplates.MdMinus2,
                3 => SessionTemplates.MdMinus3,
                4 => SessionTemplates.MdMinus4,
                _ => SessionTemplates.Off,
            };

            _data.PlannedSessions.Add(new PlannedSession
            {
                Squad = _data.Squad,
                Athlete = null,
                Date = date,
                TemplateKey = template.Key,
                ExpectedSrpe = (int)Math.Round(template.DurationMin * template.RpeMean),
                ExpectedHsrM = Math.Round(squadHsrPer90 * template.HsrShare),
            });
        }
    }
}
