using Redline.Analytics;
using Redline.Analytics.Explain;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;
using Redline.Api.Contracts;
using Redline.Api.Auth;

namespace Redline.Api.Views;

/// <summary>
/// What each role may read of a readiness result. A Coach gets the composite status per domain ("wellness below usual")
/// but no wellness or HRV numbers, which are health data (POPIA s26). CMJ and load are performance data and stay visible.
/// </summary>
public static class RoleText
{
    public static bool IsHealthDomain(ReadinessDomain domain) => domain is ReadinessDomain.Wellness or ReadinessDomain.Hrv;

    public static DomainSignalDto Domain(DomainSignal signal, CmjResult cmj, bool fullDetail) =>
        fullDetail || !IsHealthDomain(signal.Domain)
            ? new DomainSignalDto(signal.Domain.ToString(), Availability(signal.Availability, fullDetail), signal.Level.ToString(), signal.Deviation, signal.Unit, signal.Reason, PlainWords.Area(signal, cmj))
            : new DomainSignalDto(signal.Domain.ToString(), Availability(signal.Availability, fullDetail), signal.Level.ToString(), null, "", Coarse(signal), PlainWords.Area(signal, cmj));

    /// <summary>
    /// Roles without health detail never learn that an athlete declined consent: "NotConsented" becomes a neutral
    /// "NotAvailable" (review rule 17; consent must stay voluntary and free of selection pressure).
    /// </summary>
    public static string Availability(MetricAvailability availability, bool fullDetail) =>
        !fullDetail && availability == MetricAvailability.NotConsented ? "NotAvailable" : availability.ToString();

    /// <summary>A level-only description without numbers.</summary>
    public static string Coarse(DomainSignal signal)
    {
        string what = signal.Domain == ReadinessDomain.Wellness ? "Wellness" : "HRV";
        return signal.Level switch
        {
            DomainLevel.Green => $"{what} within usual range",
            DomainLevel.Amber => $"{what} below usual",
            DomainLevel.Red => $"{what} well below usual",
            DomainLevel.Context => $"{what}: check context",
            _ => signal.Availability == MetricAvailability.BuildingBaseline ? $"{what}: building baseline" : $"{what}: not available",
        };
    }

    /// <summary>Reasons as the role may read them, worst first (same order as the engine).</summary>
    public static IReadOnlyList<string> Reasons(ReadinessResult readiness, bool fullDetail)
    {
        if (fullDetail)
        {
            return readiness.Reasons;
        }
        var reasons = new List<string>();
        if (readiness.Status == ReadinessStatus.InsufficientData)
        {
            // The same words whether data is missing or was never agreed to: the difference would give the choice away.
            reasons.Add("Readiness status not available");
        }
        reasons.AddRange(readiness.Domains
            .Where(d => d.Level is DomainLevel.Red or DomainLevel.Amber)
            .OrderByDescending(d => d.Level)
            .Select(d => IsHealthDomain(d.Domain) ? Coarse(d) : d.Reason));
        reasons.AddRange(readiness.LoadFlags.Select(LoadText.Describe));
        reasons.AddRange(readiness.Domains.Where(d => d.Level == DomainLevel.Context).Select(d => IsHealthDomain(d.Domain) ? Coarse(d) : d.Reason));
        return reasons;
    }

    /// <summary>
    /// The same reasons in everyday words, worst first. Safe for every role: the wellness and heart-rate variability
    /// sentences carry no numbers, and a missing area says "not available" without saying why.
    /// </summary>
    public static List<string> PlainReasons(AthleteDaySnapshot day) =>
    [
        .. day.Readiness.Domains.Where(d => d.Level is DomainLevel.Red or DomainLevel.Amber).OrderByDescending(d => d.Level).Select(d => PlainWords.Area(d, day.Cmj)),
        .. day.Readiness.LoadFlags.Select(PlainWords.Training),
    ];

    /// <summary>
    /// The Readiness Index and its waterfall go to roles with health detail only. A Coach gets the status, not the index:
    /// the bars' penalties (penalty ÷ weight = z) and the index minus the visible bars would reveal the hidden wellness and
    /// HRV numbers (Phase 3 review, rule 24). No index either while the athlete is unavailable (availability first).
    /// </summary>
    public static ReadinessIndexDto? Index(ReadinessResult readiness, bool fullDetail, bool unavailable)
    {
        if (!fullDetail || unavailable || readiness.Index is not { } index)
        {
            return null;
        }
        var steps = index.Steps.Select(s =>
            new WaterfallStepDto(s.Key, s.Label, s.Weight, s.DeviationUsed, s.Unit, s.Penalty, s.Evidence, s.MetricKey)).ToList();
        return new ReadinessIndexDto(index.Start, steps, index.Index, ReadinessIndexResult.Label);
    }
}

/// <summary>Load flags as text (the engine's own wording).</summary>
public static class LoadText
{
    public static string Describe(Redline.Analytics.Load.LoadFlag flag) => flag.Kind switch
    {
        Redline.Analytics.Load.LoadFlagKind.RapidIncrease => Redline.Analytics.Explain.Wording.Acwr(flag.Value, Redline.Analytics.Load.AcwrMethod.Ewma),
        Redline.Analytics.Load.LoadFlagKind.WeekChange => Redline.Analytics.Explain.Wording.WeekChange(flag.Value),
        _ => FormattableString.Invariant($"monotony {flag.Value:0.0} (above the {flag.Threshold:0.0} heuristic)"),
    };

    public static LoadFlagDto Dto(Redline.Analytics.Load.LoadFlag flag) =>
        new(flag.Kind.ToString(), flag.Value, flag.Threshold, Describe(flag), PlainWords.Training(flag));
}
