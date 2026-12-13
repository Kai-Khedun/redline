using Redline.Domain;

namespace Redline.Seeder.Model;

/// <summary>Where an athlete is on a given day.</summary>
internal enum DayStatus
{
    NotJoined,
    Injured,
    RehabControl,
    ReturnToParticipation,
    ReturnToSport,
    Available,
}

/// <summary>A scripted injury and its return-to-play timeline (all days are day indices).</summary>
internal sealed record InjuryPlan(
    string AthleteKey,
    int InjuryDay,
    int MinuteOfInjury,
    int ExpectedDays,
    int? ReturnDay,
    InjurySeverity Severity,
    string BodyRegion,
    string Type,
    string Mechanism,
    string Notes,
    IReadOnlyList<(RtpStage Stage, int FromDay)> Phases)
{
    public DayStatus StatusOn(int day)
    {
        if (day <= InjuryDay || (ReturnDay is int back && day >= back))
        {
            return DayStatus.Available;
        }
        RtpStage stage = Phases.Last(p => p.FromDay <= day).Stage;
        return stage switch
        {
            RtpStage.Injured => DayStatus.Injured,
            RtpStage.RehabControl => DayStatus.RehabControl,
            RtpStage.ReturnToParticipation => DayStatus.ReturnToParticipation,
            RtpStage.ReturnToSport => DayStatus.ReturnToSport,
            _ => DayStatus.Available,
        };
    }

    /// <summary>
    /// 0 → 1 progress through the stage that contains <paramref name="day"/>. A stage still running ends at the planned
    /// return (injury day + expected days), not "tomorrow": otherwise every open rehab would look nearly finished on the
    /// demo's today (review: Mandla at 81% MSS on day 7 of a moderate calf strain).
    /// </summary>
    public double ProgressInStage(int day, int asOfDay)
    {
        int index = Phases.ToList().FindLastIndex(p => p.FromDay <= day);
        int from = Phases[index].FromDay;
        int plannedEnd = Math.Max(InjuryDay + ExpectedDays, asOfDay + 1);
        int to = index + 1 < Phases.Count ? Phases[index + 1].FromDay : (ReturnDay ?? plannedEnd);
        return Math.Clamp((day - from) / (double)Math.Max(1, to - from), 0, 1);
    }
}

internal enum MatchRole { Starter, UnusedSub }

/// <summary>A scripted match-day role. Minutes and RPE are fixed for starters.</summary>
internal sealed record ForcedMatchRole(MatchRole Role, int Minutes = 0, int Rpe = 0);

/// <summary>A scripted change to one training session.</summary>
/// <param name="DurationFactor">Multiplier on the template duration.</param>
/// <param name="RpeShift">Added to the sampled RPE.</param>
/// <param name="FixedDurationMin">Replaces the duration when set.</param>
/// <param name="FixedRpe">Replaces the RPE when set.</param>
/// <param name="HsrShare">Replaces the template HSR share when set.</param>
/// <param name="MaxSpeedShareOfMss">Replaces the template peak-speed share when set.</param>
internal sealed record TrainingOverride(
    double DurationFactor = 1.0,
    int RpeShift = 0,
    int? FixedDurationMin = null,
    int? FixedRpe = null,
    double? HsrShare = null,
    double? MaxSpeedShareOfMss = null);

/// <summary>Additive effects of life stress (or an injury) on morning measures.</summary>
internal sealed record MorningEffect(
    double Fatigue = 0,
    double Sleep = 0,
    double Soreness = 0,
    double Stress = 0,
    double Mood = 0,
    double LnRmssd = 0,
    double RestingHr = 0,
    double SleepHours = 0)
{
    public MorningEffect Plus(MorningEffect other) => new(
        Fatigue + other.Fatigue, Sleep + other.Sleep, Soreness + other.Soreness, Stress + other.Stress, Mood + other.Mood,
        LnRmssd + other.LnRmssd, RestingHr + other.RestingHr, SleepHours + other.SleepHours);

    public MorningEffect Scale(double factor) => new(
        Fatigue * factor, Sleep * factor, Soreness * factor, Stress * factor, Mood * factor,
        LnRmssd * factor, RestingHr * factor, SleepHours * factor);
}

/// <summary>
/// The four demo storylines (brief §3) as explicit overrides on top of the physiological model,
/// plus the supporting events that make them coherent. Every day is anchored to the as-of date
/// (the Wednesday of Sipho's second match in the congested week), so the story always ends "today".
/// </summary>
internal sealed class StorylinePlan
{
    private readonly int _asOf;

    public StorylinePlan(int asOfDay)
    {
        _asOf = asOfDay;
        Injuries =
        [
            // Storyline 2: Liam Petersen, hamstring strain in week 9 during the MD-3 max-velocity block.
            new InjuryPlan(
                Roster.Liam,
                InjuryDay: asOfDay - 77,
                MinuteOfInjury: 50,
                ExpectedDays: 84,
                ReturnDay: null,
                InjurySeverity.Severe,
                BodyRegion: "Right posterior thigh",
                Type: "Hamstring strain (biceps femoris long head)",
                Mechanism: "Non-contact, high-speed running (MD-3 max-velocity drill)",
                Notes: "Synthetic demo record. MRI: intramuscular tendon involvement. Criteria-based progression, control → chaos running.",
                Phases:
                [
                    (RtpStage.Injured, asOfDay - 76),
                    (RtpStage.RehabControl, asOfDay - 72),
                    (RtpStage.ReturnToParticipation, asOfDay - 34),
                    (RtpStage.ReturnToSport, asOfDay - 13),
                ]),
            // Mandla Mahlangu, calf strain at MD-3 a week ago: the reason Sipho is thrown back in.
            new InjuryPlan(
                Roster.Mandla,
                InjuryDay: asOfDay - 7,
                MinuteOfInjury: 35,
                ExpectedDays: 21,
                ReturnDay: null,
                InjurySeverity.Moderate,
                BodyRegion: "Left calf",
                Type: "Calf strain (medial gastrocnemius)",
                Mechanism: "Non-contact, acceleration",
                Notes: "Synthetic demo record.",
                Phases: [(RtpStage.Injured, asOfDay - 6), (RtpStage.RehabControl, asOfDay - 4)]),
            // Historic, resolved injuries (closed RTP cases with a shared sign-off).
            new InjuryPlan(
                Roster.Karabo,
                InjuryDay: asOfDay - 119,
                MinuteOfInjury: 40,
                ExpectedDays: 14,
                ReturnDay: asOfDay - 107,
                InjurySeverity.Moderate,
                BodyRegion: "Right ankle",
                Type: "Lateral ankle sprain",
                Mechanism: "Contact, tackle",
                Notes: "Synthetic demo record.",
                Phases:
                [
                    (RtpStage.Injured, asOfDay - 118),
                    (RtpStage.RehabControl, asOfDay - 116),
                    (RtpStage.ReturnToParticipation, asOfDay - 110),
                    (RtpStage.ReturnToSport, asOfDay - 108),
                ]),
            new InjuryPlan(
                Roster.Kagiso,
                InjuryDay: asOfDay - 64,
                MinuteOfInjury: 30,
                ExpectedDays: 21,
                ReturnDay: asOfDay - 46,
                InjurySeverity.Moderate,
                BodyRegion: "Left groin",
                Type: "Adductor longus strain",
                Mechanism: "Non-contact, change of direction",
                Notes: "Synthetic demo record.",
                Phases:
                [
                    (RtpStage.Injured, asOfDay - 63),
                    (RtpStage.RehabControl, asOfDay - 61),
                    (RtpStage.ReturnToParticipation, asOfDay - 52),
                    (RtpStage.ReturnToSport, asOfDay - 49),
                ]),
        ];
    }

    public IReadOnlyList<InjuryPlan> Injuries { get; }

    /// <summary>Storyline 4: Kayden Moodley, academy call-up, first day with the squad.</summary>
    public int KaydenJoinDay => _asOf - 12;

    /// <summary>Kayden's guardian gives consent the day before his first session (no data before consent).</summary>
    public int KaydenGuardianConsentDay => _asOf - 13;

    /// <summary>Kayden's first weekly CMJ: only one so far, so his CMJ baseline is still building (1/2).</summary>
    public int KaydenFirstMonitoringCmjDay => _asOf - 2;

    /// <summary>Storyline 1: Sipho's five-week bench spell (unused sub, reserve-group training intensity).</summary>
    public bool IsSiphoBenchPeriod(int day) => day >= _asOf - 39 && day <= _asOf - 5;

    /// <summary>Scripted match-day roles (Sipho benched, then started twice in five days).</summary>
    public ForcedMatchRole? ForcedRole(string key, int day)
    {
        if (key != Roster.Sipho)
        {
            return null;
        }
        if (day == _asOf - 4)
        {
            return new ForcedMatchRole(MatchRole.Starter, Minutes: 94, Rpe: 8);
        }
        if (day == _asOf)
        {
            return new ForcedMatchRole(MatchRole.Starter, Minutes: 95, Rpe: 9);
        }
        return IsSiphoBenchPeriod(day) ? new ForcedMatchRole(MatchRole.UnusedSub) : null;
    }

    /// <summary>Scripted training changes.</summary>
    public TrainingOverride? Training(string key, int day, MatchDayCode code)
    {
        if (key == Roster.Sipho)
        {
            if (IsSiphoBenchPeriod(day))
            {
                // Out of favour: trains with the reserve group, shorter and easier; short top-ups only.
                return code == MatchDayCode.MDPlus1
                    ? new TrainingOverride(FixedDurationMin: 30, FixedRpe: 5)
                    : new TrainingOverride(DurationFactor: 0.85, RpeShift: -1);
            }
            if (day == _asOf - 2)
            {
                return new TrainingOverride(FixedRpe: 6); // MD-2 feels hard two days after an unaccustomed 94 minutes
            }
        }

        if (key == Roster.Liam)
        {
            if (day == _asOf - 10)
            {
                return new TrainingOverride(HsrShare: 0.80);
            }
            if (day == _asOf - 3)
            {
                return new TrainingOverride(HsrShare: 0.88); // late-stage "chaos" running near his match demand
            }
            if (code == MatchDayCode.MDMinus3 && day >= _asOf - 13)
            {
                return new TrainingOverride(MaxSpeedShareOfMss: 0.92);
            }
        }
        return null;
    }

    /// <summary>
    /// Storyline 3: Thabo's sleep and stress drop over the last week (life events outside football), with HRV down and
    /// resting HR up while his training load stays normal. Storyline 1: Sipho's soreness/fatigue build up in the
    /// congested week. Liam's mood dips after his injury.
    /// </summary>
    public MorningEffect? Morning(string key, int day)
    {
        if (key == Roster.Thabo)
        {
            double[] ramp = [0.3, 0.45, 0.6, 0.85, 1.0, 1.0, 1.0];
            int index = day - (_asOf - 6);
            if (index >= 0 && index < ramp.Length)
            {
                var full = new MorningEffect(Fatigue: -0.8, Sleep: -1.7, Soreness: -0.1, Stress: -1.8, Mood: -0.9,
                    LnRmssd: -0.30, RestingHr: 5, SleepHours: -1.6);
                return full.Scale(ramp[index]);
            }
        }

        if (key == Roster.Sipho)
        {
            // Congested week on top of five weeks without match minutes: soreness and fatigue have built up by the
            // morning of his second start (on top of the generic post-match response). Intended demo state (Phase 2):
            // Flag = wellness amber (z ≈ −1.6, kept ≥ 0.5 SD past the amber line so an RNG change can't silently drop it)
            // + a CMJ dip 48 h after his first start, plus the load badge.
            // As-of morning only: the day before is part of his 28-day baseline, and a dip there would mask today's.
            if (day == _asOf)
            {
                return new MorningEffect(Fatigue: -2.0, Soreness: -1.9, Sleep: -0.4, Mood: -1.0);
            }
        }

        if (key == Roster.Liam)
        {
            int injuryDay = _asOf - 77;
            if (day > injuryDay && day <= injuryDay + 14)
            {
                return new MorningEffect(Stress: -0.3, Mood: -0.6);
            }
        }
        return null;
    }

    /// <summary>Storyline athletes always check in during the window the demo looks at.</summary>
    public double? WellnessComplianceOverride(string key, int day)
    {
        if (key == Roster.Thabo && day >= _asOf - 27)
        {
            return 1.0;
        }
        if ((key == Roster.Sipho || key == Roster.Liam) && day >= _asOf - 13)
        {
            return 1.0;
        }
        return null;
    }

    /// <summary>
    /// Storyline athletes have complete data in the last six weeks: no missing RPE and no GPS dropouts,
    /// so their load story is not muddied by data-quality noise.
    /// </summary>
    public bool IsDataCompleteWindow(string key, int day) =>
        day >= _asOf - 42 && key is Roster.Sipho or Roster.Liam or Roster.Thabo;

    /// <summary>Liam's CMJ as a share of his baseline as he returns (testing restarts 21 days after the injury).</summary>
    public double? LiamCmjShareOfBaseline(int day)
    {
        int firstTest = _asOf - 56;
        if (day < firstTest)
        {
            return null;
        }
        double progress = (day - firstTest) / (double)(_asOf - firstTest);
        return 0.80 + 0.11 * progress;
    }

    /// <summary>
    /// Extra CMJ factor on top of the model: Sipho's test 48 h after his first start in six weeks is a little lower,
    /// so his Flag (wellness + CMJ caution) has margin on both domains (review rule 18).
    /// </summary>
    public double CmjFactor(string key, int day) => key == Roster.Sipho && day == _asOf - 2 ? 0.987 : 1.0;
}
