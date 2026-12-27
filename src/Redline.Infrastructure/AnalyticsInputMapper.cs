using Redline.Analytics;
using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;
using Redline.Analytics.Wellness;
using Redline.Domain;

namespace Redline.Infrastructure;

/// <summary>
/// Turns stored domain rows into engine inputs. Pure mapping (no DbContext), so the seeder, the tests and the API all
/// build the engine's input the same way.
/// </summary>
public static class AnalyticsInputMapper
{
    /// <summary>
    /// The engine input for one athlete, using only data up to and including <paramref name="asOf"/>.
    ///
    /// Consent is checked at REQUEST time (<paramref name="consentCheckedOn"/>, the demo's "today"), never at the analysed
    /// day: once consent is withdrawn, no past day may be recomputed from that data (POPIA s11; brief §14.4 "withdrawal
    /// takes effect immediately"). Each category gates its own data:
    ///   GPS &amp; performance → session RPE and jump tests;  HRV &amp; wellness → wellness answers and HRV.
    ///
    /// History starts at the athlete's first session (never before they joined), so days with no data at all are not
    /// mistaken for rest days. Onboarding/pre-season CMJ baseline tests count as CMJ sessions.
    /// </summary>
    /// <param name="athlete">The athlete.</param>
    /// <param name="participations">The athlete's session participations (with Session loaded).</param>
    /// <param name="wellness">The athlete's wellness entries.</param>
    /// <param name="hrv">The athlete's HRV readings.</param>
    /// <param name="cmj">The athlete's CMJ monitoring tests.</param>
    /// <param name="baselineTests">The athlete's baseline tests.</param>
    /// <param name="consents">The athlete's consent records.</param>
    /// <param name="asOf">The day to analyse (inclusive).</param>
    /// <param name="consentCheckedOn">The request-time "today" (demo clock). Consent is evaluated on the later of this and <paramref name="asOf"/>.</param>
    /// <param name="sessionMedianRpe">Optional: median RPE of the whole squad for a session, used to impute a missing RPE.</param>
    public static AthleteAnalyticsInput ForAthlete(
        Athlete athlete,
        IEnumerable<SessionParticipation> participations,
        IEnumerable<WellnessEntry> wellness,
        IEnumerable<HrvReading> hrv,
        IEnumerable<CmjTest> cmj,
        IEnumerable<BaselineTest> baselineTests,
        IEnumerable<ConsentRecord> consents,
        DateOnly asOf,
        DateOnly consentCheckedOn,
        Func<Session, double?>? sessionMedianRpe = null)
    {
        var consentList = consents.ToList();
        DateOnly consentDay = consentCheckedOn > asOf ? consentCheckedOn : asOf;
        bool isMinor = athlete.IsMinorOn(consentDay);
        bool wellnessConsented = HasConsent(consentList, ConsentType.HrvWellness, consentDay, isMinor);
        bool performanceConsented = HasConsent(consentList, ConsentType.GpsPerformance, consentDay, isMinor);

        var dated = participations.Where(p => p.Session.Date <= asOf).ToList();
        DateOnly firstSession = dated.Count > 0 ? dated.Min(p => p.Session.Date) : athlete.JoinedOn;
        DateOnly historyStart = firstSession > athlete.JoinedOn ? firstSession : athlete.JoinedOn;

        List<SessionLoadInput> sessions = performanceConsented
            ? [.. dated.Select(p => new SessionLoadInput(p.Session.Date, p.DurationMin, p.Rpe, p.Rpe is null ? sessionMedianRpe?.Invoke(p.Session) : null))]
            : [];

        List<CmjTestInput> cmjInputs = performanceConsented
            ? [.. cmj.Where(c => c.Date <= asOf)
                .Select(c => new CmjTestInput(c.Date, c.JumpHeightCm, c.RsiMod))
                .Concat(baselineTests
                    .Where(b => b.TestType == BaselineTestType.Cmj && b.State == BaselineTestState.Completed
                        && b.Value is not null && b.Unit == "cm" && b.TestedOn <= asOf)
                    .Select(b => new CmjTestInput(b.TestedOn, b.Value!.Value, null)))
                .OrderBy(c => c.Date)]
            : [];

        List<WellnessAnswer> wellnessInputs = wellnessConsented
            ? [.. wellness.Where(w => w.Date <= asOf).Select(w => new WellnessAnswer(w.Date, w.Fatigue, w.Sleep, w.Soreness, w.Stress, w.Mood))]
            : [];
        List<HrvReadingInput> hrvInputs = wellnessConsented
            ? [.. hrv.Where(h => h.Date <= asOf).Select(h => new HrvReadingInput(h.Date, h.LnRmssd, h.RestingHr))]
            : [];

        return new AthleteAnalyticsInput(historyStart, sessions, wellnessInputs, hrvInputs, cmjInputs,
            WellnessAndHrvConsented: wellnessConsented, PerformanceConsented: performanceConsented);
    }

    /// <summary>
    /// Consent on a date = the latest decision recorded by the end of that day (append-only history), if it is a "yes"
    /// from the right person (see <see cref="IsActiveGrant"/>).
    /// </summary>
    /// <param name="consents">The athlete's consent records.</param>
    /// <param name="type">Consent category.</param>
    /// <param name="onDate">Date to check.</param>
    /// <param name="isMinor">The athlete is under 18 on <paramref name="onDate"/>.</param>
    public static bool HasConsent(IEnumerable<ConsentRecord> consents, ConsentType type, DateOnly onDate, bool isMinor) =>
        IsActiveGrant(LatestDecision(consents, type, onDate), isMinor);

    /// <summary>The latest decision about one category recorded by the end of a day, or null.</summary>
    public static ConsentRecord? LatestDecision(IEnumerable<ConsentRecord> consents, ConsentType type, DateOnly onDate)
    {
        var endOfDay = onDate.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        return consents
            .Where(c => c.ConsentType == type && c.TimestampUtc <= endOfDay)
            .OrderBy(c => c.TimestampUtc)
            .LastOrDefault();
    }

    /// <summary>
    /// Whether a latest decision is an active "yes". It must come from the person who can consent now: for an under-18
    /// a parent or guardian (POPIA ss34–35), for an adult the athlete (s11(1)(a)). So a guardian's "yes" lapses when the
    /// athlete turns 18 and stays off until they choose for themselves; nothing carries over silently.
    /// </summary>
    public static bool IsActiveGrant(ConsentRecord? latest, bool isMinor) =>
        latest is { Granted: true } && latest.GivenBy == (isMinor ? ConsentGivenBy.Guardian : ConsentGivenBy.Self);

    /// <summary>
    /// Median RPE of the squad mates who rated each session: the same-session value used for imputation.
    /// Only athletes whose GPS &amp; performance consent is active on <paramref name="consentCheckedOn"/> contribute (a withdrawn
    /// athlete's ratings must not keep feeding anyone's numbers). Keyed by SessionId; by reference only when Ids are not
    /// assigned yet (in-memory seed data), so untracked queries still match.
    /// </summary>
    /// <param name="participations">All participations of the sessions (whole squad), with Session loaded.</param>
    /// <param name="consents">All consent records of the squad.</param>
    /// <param name="consentCheckedOn">Request-time "today".</param>
    public static Func<Session, double?> SessionMedianRpeLookup(
        IEnumerable<SessionParticipation> participations,
        IEnumerable<ConsentRecord> consents,
        DateOnly consentCheckedOn)
    {
        var consentsByAthlete = consents.GroupBy(c => c.AthleteId != 0 ? (object)c.AthleteId : c.Athlete).ToDictionary(g => g.Key, g => g.ToList());
        bool Consented(SessionParticipation p) =>
            consentsByAthlete.TryGetValue(p.AthleteId != 0 ? p.AthleteId : p.Athlete, out var list)
            && HasConsent(list, ConsentType.GpsPerformance, consentCheckedOn, p.Athlete?.IsMinorOn(consentCheckedOn) ?? true); // unknown age: fail closed

        static object Key(Session s) => s.Id != 0 ? s.Id : s;
        var medians = participations
            .Where(p => p.Rpe is not null && Consented(p))
            .GroupBy(p => Key(p.Session))
            .ToDictionary(g => g.Key, g => Stats.Median([.. g.Select(p => (double)p.Rpe!.Value)]));
        return session => medians.TryGetValue(Key(session), out double median) ? median : null;
    }
}
