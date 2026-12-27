using Microsoft.EntityFrameworkCore;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Onboarding;

/// <summary>
/// The rules behind onboarding (brief §4.5), kept in one place: step order, which consent each step needs, the
/// health-screen questions and body-map regions, and the valid range of every baseline test.
/// </summary>
public static class OnboardingRules
{
    /// <summary>Privacy notice version in force (the seeded consents use the same version).</summary>
    public const string ConsentVersion = "2026.3";

    /// <summary>Steps in the order the athlete goes through them.</summary>
    public static readonly IReadOnlyList<OnboardingStep> Order =
    [
        OnboardingStep.Welcome, OnboardingStep.Consent, OnboardingStep.GuardianConsent, OnboardingStep.Profile, OnboardingStep.HealthScreen,
        OnboardingStep.BaselineTests, OnboardingStep.DevicePairing, OnboardingStep.CheckinSetup, OnboardingStep.CardMint,
    ];

    /// <summary>Health-screen yes/no questions (keys; the wording lives in the web app).</summary>
    public static readonly IReadOnlySet<string> HealthQuestions = new HashSet<string>(StringComparer.Ordinal)
    {
        "current-pain", "surgery-2y", "cardiac-symptoms", "family-cardiac", "heart-told", "medication", "illness-2w", "concussion-12m",
    };

    /// <summary>
    /// Heart questions (AHA 14-element screen, Maron et al. 2014, Circulation 130:1303–1334): a "yes" needs the medical
    /// team, and maximal tests wait for a doctor's clearance.
    /// </summary>
    public static readonly IReadOnlySet<string> CardiacQuestions = new HashSet<string>(StringComparer.Ordinal)
    {
        "cardiac-symptoms", "family-cardiac", "heart-told",
    };

    /// <summary>Maximal efforts that wait for the doctor after a heart "yes" (they can still be scheduled).</summary>
    public static readonly IReadOnlySet<BaselineTestType> MaximalTests = new HashSet<BaselineTestType>
    {
        BaselineTestType.Sprint10, BaselineTestType.Sprint30, BaselineTestType.MaxSpeed, BaselineTestType.Ift3015, BaselineTestType.YoYoIr1,
    };

    /// <summary>Body-map regions.</summary>
    public static readonly IReadOnlySet<string> BodyRegions = new HashSet<string>(StringComparer.Ordinal)
    {
        "head-neck", "shoulder", "upper-arm", "elbow-forearm", "wrist-hand", "chest", "abdomen", "upper-back", "lower-back",
        "hip-groin", "quadriceps", "hamstring", "knee", "calf", "shin", "ankle", "foot",
    };

    /// <summary>
    /// A baseline test: unit, the consent that covers it, the plausible range of a value, and (for stage-based tests) the
    /// step results come in: the 30-15 IFT ends on a 0.5 km/h stage, the Yo-Yo IR1 on a 40 m shuttle.
    /// </summary>
    public sealed record TestRule(BaselineTestType Type, string Unit, ConsentType Consent, double Min, double Max, double? Step = null);

    /// <summary>
    /// Every onboarding test (brief §4.5 step 5). Ranges catch typos: a 10 m sprint under 1.45 s or a 30-15 IFT above
    /// 23 km/h is faster than published elite values (Haugen et al. 2013; Buchheit 2008).
    /// </summary>
    public static readonly IReadOnlyList<TestRule> Tests =
    [
        new(BaselineTestType.Cmj, "cm", ConsentType.GpsPerformance, 15, 80),
        new(BaselineTestType.Sprint10, "s", ConsentType.GpsPerformance, 1.45, 2.5),
        new(BaselineTestType.Sprint30, "s", ConsentType.GpsPerformance, 3.7, 6.0),
        new(BaselineTestType.MaxSpeed, "m/s", ConsentType.GpsPerformance, 6.0, 10.5),
        new(BaselineTestType.Ift3015, "km/h", ConsentType.GpsPerformance, 12, 23, Step: 0.5),
        new(BaselineTestType.YoYoIr1, "m", ConsentType.GpsPerformance, 200, 4000, Step: 40),
        new(BaselineTestType.RestingHr, "bpm", ConsentType.HrvWellness, 30, 100),
        new(BaselineTestType.MorningHrv, "ms", ConsentType.HrvWellness, 5, 250),
    ];

    /// <summary>The 30 m time includes the first 10 m, and the last 20 m take at least this long (s).</summary>
    public const double MinSprint10To30GapS = 2.0;

    /// <summary>Plausible standing height for the growth tracker (cm).</summary>
    public const double MinHeightCm = 140, MaxHeightCm = 215;

    /// <summary>Plausible body mass (kg).</summary>
    public const double MinMassKg = 45, MaxMassKg = 130;

    /// <summary>Plausible age for a squad member at onboarding.</summary>
    public const int MinAge = 14, MaxAge = 45;

    /// <summary>
    /// Whether a consent decision is an active "yes". For an under-18 only a guardian's "yes" counts (POPIA s35): the
    /// athlete's own "yes" never does. For an adult only their own "yes" counts: a guardian's lapses at 18.
    /// </summary>
    public static bool IsActive(ConsentRecord? latest, bool isMinor) => Infrastructure.AnalyticsInputMapper.IsActiveGrant(latest, isMinor);

    /// <summary>The latest decision per consent type (records up to now).</summary>
    public static async Task<Dictionary<ConsentType, ConsentRecord>> LatestConsentsAsync(RedlineDbContext db, int athleteId, DateTime nowUtc, CancellationToken ct)
    {
        var records = await db.ConsentRecords.AsNoTracking().Where(c => c.AthleteId == athleteId && c.TimestampUtc <= nowUtc).ToListAsync(ct);
        return records.GroupBy(c => c.ConsentType).ToDictionary(g => g.Key, g => g.OrderBy(c => c.TimestampUtc).ThenBy(c => c.Id).Last());
    }

    /// <summary>Sets (or creates) a step's state.</summary>
    public static async Task SetStepAsync(RedlineDbContext db, int athleteId, OnboardingStep step, OnboardingState state, DateTime nowUtc, CancellationToken ct)
    {
        var row = await db.OnboardingProgress.FirstOrDefaultAsync(o => o.AthleteId == athleteId && o.Step == step, ct);
        if (row is null)
        {
            db.OnboardingProgress.Add(new OnboardingProgress { AthleteId = athleteId, Step = step, State = state, UpdatedUtc = nowUtc });
        }
        else if (row.State != state)
        {
            row.State = state;
            row.UpdatedUtc = nowUtc;
        }
    }

    /// <summary>
    /// After consent changes: a step whose consent is off is skipped (NotRequired); one waiting on a guardian says so;
    /// one whose consent is back on reopens if it was skipped (baseline tests count as done if the tests on file already
    /// cover them). A finished step stays finished whatever happens to consent later.
    /// </summary>
    public static async Task RefreshConsentStepsAsync(RedlineDbContext db, int athleteId, IReadOnlyDictionary<ConsentType, bool> active,
        IReadOnlySet<ConsentType> pending, bool isMinor, DateTime nowUtc, CancellationToken ct)
    {
        var steps = await db.OnboardingProgress.Where(o => o.AthleteId == athleteId).ToDictionaryAsync(o => o.Step, ct);
        OnboardingState Current(OnboardingStep s) => steps.TryGetValue(s, out var row) ? row.State : OnboardingState.NotStarted;

        async Task Gate(OnboardingStep step, params ConsentType[] needs)
        {
            var state = Current(step);
            if (state == OnboardingState.Complete)
            {
                return;
            }
            bool on = needs.Any(t => active.GetValueOrDefault(t));
            bool waiting = !on && needs.Any(pending.Contains);
            var reopened = step == OnboardingStep.BaselineTests && await BaselinesDoneAsync(db, athleteId, active, ct)
                ? OnboardingState.Complete
                : OnboardingState.NotStarted;
            var next = on
                ? (state is OnboardingState.NotRequired or OnboardingState.WaitingForGuardian ? reopened : state)
                : waiting ? OnboardingState.WaitingForGuardian : OnboardingState.NotRequired;
            await SetStepAsync(db, athleteId, step, next, nowUtc, ct);
        }

        await SetStepAsync(db, athleteId, OnboardingStep.GuardianConsent,
            !isMinor ? OnboardingState.NotRequired : pending.Count > 0 ? OnboardingState.WaitingForGuardian : OnboardingState.Complete, nowUtc, ct);
        await Gate(OnboardingStep.HealthScreen, ConsentType.HealthMedical);
        await Gate(OnboardingStep.BaselineTests, ConsentType.GpsPerformance, ConsentType.HrvWellness);
        await Gate(OnboardingStep.DevicePairing, ConsentType.GpsPerformance);
        await Gate(OnboardingStep.CheckinSetup, ConsentType.HrvWellness);
        await Gate(OnboardingStep.CardMint, ConsentType.GpsPerformance);
    }

    /// <summary>
    /// Baseline tests are done when every test the athlete's active consent covers is completed or scheduled (the 30-15
    /// IFT or the Yo-Yo IR1 counts once).
    /// </summary>
    public static async Task<bool> BaselinesDoneAsync(RedlineDbContext db, int athleteId, IReadOnlyDictionary<ConsentType, bool> active, CancellationToken ct)
    {
        var have = (await db.BaselineTests.Where(b => b.AthleteId == athleteId).Select(b => b.TestType).ToListAsync(ct)).ToHashSet();
        bool Allowed(ConsentType t) => active.GetValueOrDefault(t);
        var needed = Tests.Where(t => Allowed(t.Consent) && t.Type is not (BaselineTestType.Ift3015 or BaselineTestType.YoYoIr1)).Select(t => t.Type);
        bool aerobic = !Allowed(ConsentType.GpsPerformance) || have.Contains(BaselineTestType.Ift3015) || have.Contains(BaselineTestType.YoYoIr1);
        return needed.All(have.Contains) && aerobic;
    }

    /// <summary>The first step still to do, or null.</summary>
    public static OnboardingStep? NextStep(IReadOnlyDictionary<OnboardingStep, OnboardingState> steps) =>
        Order.Cast<OnboardingStep?>().FirstOrDefault(s => steps.GetValueOrDefault(s!.Value, OnboardingState.NotStarted) is not (OnboardingState.Complete or OnboardingState.NotRequired));

    /// <summary>Default role label for a position.</summary>
    public static string Label(Position position) => position switch
    {
        Position.GK => "GK",
        Position.CB => "CB",
        Position.FB => "FB",
        Position.CM => "CM",
        Position.W => "W",
        _ => "ST",
    };
}
