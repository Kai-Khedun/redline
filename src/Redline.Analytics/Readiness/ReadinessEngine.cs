using System.Globalization;
using Redline.Analytics.Explain;
using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Wellness;

namespace Redline.Analytics.Readiness;

/// <summary>Overall status. Always shown with an icon and a label, never colour alone.</summary>
public enum ReadinessStatus
{
    /// <summary>● All available domains within the usual range.</summary>
    Ready,
    /// <summary>▲ One domain beyond 1 SD in the bad direction (or HRV outside its band).</summary>
    Caution,
    /// <summary>◆ One domain beyond 2 SD, or caution on ≥ 2 domains. Means "talk to the player".</summary>
    Flag,
    /// <summary>○ Two or more domains unavailable (building baseline, no recent data or not consented).</summary>
    InsufficientData,
}

/// <summary>The three physiological/perceptual domains of the status.</summary>
public enum ReadinessDomain
{
    /// <summary>Wellness questionnaire (wellness z).</summary>
    Wellness,
    /// <summary>HRV trend (SWC units).</summary>
    Hrv,
    /// <summary>CMJ (SD units).</summary>
    Cmj,
}

/// <summary>Level of one domain.</summary>
public enum DomainLevel
{
    /// <summary>Within usual range.</summary>
    Green,
    /// <summary>Beyond 1 unit in the bad direction (or HRV above band: check context).</summary>
    Amber,
    /// <summary>Beyond 2 units in the bad direction.</summary>
    Red,
    /// <summary>Not available today.</summary>
    Unavailable,
    /// <summary>
    /// "Check context": shown with a reason, but not a bad direction, so it doesn't count towards Caution or Flag
    /// (HRV above its band: not automatically good, not a warning either). Decided in the Phase 2 review.
    /// </summary>
    Context,
}

/// <summary>One domain's contribution to today's status.</summary>
/// <param name="Domain">Which domain.</param>
/// <param name="Availability">Why it is or isn't available.</param>
/// <param name="Level">Green / amber / red / unavailable.</param>
/// <param name="Deviation">Signed deviation (negative = worse): SD units for wellness and CMJ, SWC units for HRV.</param>
/// <param name="BadDirectionDeviation">max(0, −deviation), 0 when unavailable or within noise. Feeds the index.</param>
/// <param name="Unit">"SD" or "SWC".</param>
/// <param name="Reason">Plain-language reason.</param>
public sealed record DomainSignal(
    ReadinessDomain Domain,
    MetricAvailability Availability,
    DomainLevel Level,
    double? Deviation,
    double BadDirectionDeviation,
    string Unit,
    string Reason);

/// <summary>One bar of the explainable waterfall.</summary>
/// <param name="Key">"wellness", "hrv", "cmj", "load" or "floor".</param>
/// <param name="Label">Bar label.</param>
/// <param name="Weight">Configured weight.</param>
/// <param name="DeviationUsed">min(bad-direction deviation, cap) that was multiplied by the weight.</param>
/// <param name="Unit">Unit of <paramref name="DeviationUsed"/>: "SD" (wellness, CMJ), "SWC" (HRV) or "flags" (load).</param>
/// <param name="Penalty">Points removed (rounded to 0.1; the bars sum exactly to the index).</param>
/// <param name="Evidence">Value, baseline and threshold behind the bar.</param>
/// <param name="MetricKey">Key into <see cref="MetricCatalog"/> for the formula and citation.</param>
public sealed record WaterfallStep(string Key, string Label, double Weight, double DeviationUsed, string Unit, decimal Penalty, string Evidence, string MetricKey);

/// <summary>Readiness Index (0–100): a visual summary of today's signals, not a prediction.</summary>
/// <param name="Start">Always 100.</param>
/// <param name="Steps">The penalty bars in order.</param>
/// <param name="Index">Start − Σ penalties (exact, decimal arithmetic).</param>
public sealed record ReadinessIndexResult(decimal Start, IReadOnlyList<WaterfallStep> Steps, decimal Index)
{
    /// <summary>The label the UI must show next to the index.</summary>
    public const string Label = "Summary of today's signals, not a prediction";
}

/// <summary>Today's readiness for one athlete.</summary>
/// <param name="Status">Overall status.</param>
/// <param name="Domains">Wellness, HRV and CMJ signals.</param>
/// <param name="LoadFlags">Load-context flags (badge only).</param>
/// <param name="Index">The waterfall, or null when the status is InsufficientData.</param>
/// <param name="Reasons">Plain-language reasons, worst first.</param>
public sealed record ReadinessResult(
    ReadinessStatus Status,
    IReadOnlyList<DomainSignal> Domains,
    IReadOnlyList<LoadFlag> LoadFlags,
    ReadinessIndexResult? Index,
    IReadOnlyList<string> Reasons);

/// <summary>
/// The readiness rule (brief §5.8; research notes §7, opinion grounded in Robertson et al. 2017 and Rebelo et al. 2026).
/// Every athlete is compared only with their own baseline. Load context adds a badge but never changes the status.
/// </summary>
public static class ReadinessEngine
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Wellness domain: deviation = wellness z (SD units).</summary>
    /// <param name="wellness">Wellness result.</param>
    /// <param name="config">Amber/red thresholds.</param>
    public static DomainSignal FromWellness(WellnessResult wellness, AnalyticsConfig config)
    {
        if (wellness.Availability != MetricAvailability.Available || wellness.WellnessZ is not double z)
        {
            return Unavailable(ReadinessDomain.Wellness, wellness.Availability, "SD", wellness.Baseline);
        }
        // No noise model for wellness, so the brief's formula applies: small dips still cost a little. Say so.
        string reason = z < 0 && -z <= config.AmberDeviationSd
            ? string.Create(Invariant, $"wellness z {z:0.00} (within usual range; small dips still count in the summary)")
            : string.Create(Invariant, $"wellness z {z:0.00} ({Wording.VersusUsual(z)})");
        return Graded(ReadinessDomain.Wellness, z, "SD", config, reason);
    }

    /// <summary>
    /// HRV domain: deviation = (roll7 − base60) / SWC. Below the band: amber (red beyond 2 SWC). Inside the band: green
    /// and no penalty (the band IS the smallest worthwhile change). Above the band: "check context" (not green, not a
    /// warning, no penalty), because higher HRV is not automatically better (saturation).
    /// </summary>
    /// <param name="hrv">HRV result.</param>
    /// <param name="config">Amber/red thresholds.</param>
    public static DomainSignal FromHrv(HrvResult hrv, AnalyticsConfig config)
    {
        if (hrv.Availability != MetricAvailability.Available || hrv.DeviationSwc is not double deviation)
        {
            return Unavailable(ReadinessDomain.Hrv, hrv.Availability, "SWC", hrv.BaselineValues);
        }
        if (hrv.Position == HrvBandPosition.Above)
        {
            return new DomainSignal(ReadinessDomain.Hrv, hrv.Availability, DomainLevel.Context, deviation, 0, "SWC",
                "HRV 7-day average above normal range: check context");
        }
        if (hrv.Position == HrvBandPosition.Within)
        {
            return new DomainSignal(ReadinessDomain.Hrv, hrv.Availability, DomainLevel.Green, deviation, 0, "SWC",
                "HRV 7-day average within normal range");
        }
        return Graded(ReadinessDomain.Hrv, deviation, "SWC", config,
            string.Create(Invariant, $"HRV 7-day average below normal range ({deviation:0.0} SWC)"));
    }

    /// <summary>CMJ domain: deviation in SD units; a change within noise (|Δ| ≤ TE) is green with no penalty.</summary>
    /// <param name="cmj">CMJ result.</param>
    /// <param name="config">Amber/red thresholds.</param>
    public static DomainSignal FromCmj(CmjResult cmj, AnalyticsConfig config)
    {
        if (cmj.Availability != MetricAvailability.Available || cmj.DeviationSd is not double deviation)
        {
            return Unavailable(ReadinessDomain.Cmj, cmj.Availability, "SD", cmj.Baseline);
        }
        if (cmj.IsWithinNoise)
        {
            return new DomainSignal(ReadinessDomain.Cmj, cmj.Availability, DomainLevel.Green, deviation, 0, "SD", Wording.Cmj(cmj));
        }
        return Graded(ReadinessDomain.Cmj, deviation, "SD", config,
            string.Create(Invariant, $"{Wording.Cmj(cmj)} ({cmj.ChangePct:0.0}%)"));
    }

    /// <summary>
    /// Status: ≥ 2 domains unavailable → InsufficientData; any red, or ≥ 2 amber/red → Flag; one amber → Caution; else Ready.
    /// Index: 100 − Σ weight × min(bad-direction deviation, 3); load deviation = number of active load flags (0–3) because
    /// load has no SD scale. Each penalty is rounded to 0.1 first so the waterfall bars sum exactly to the index.
    /// </summary>
    /// <param name="wellness">Wellness result.</param>
    /// <param name="hrv">HRV result.</param>
    /// <param name="cmj">CMJ result.</param>
    /// <param name="load">Load summary (for the badge and the load bar).</param>
    /// <param name="config">Thresholds and weights.</param>
    public static ReadinessResult Assess(WellnessResult wellness, HrvResult hrv, CmjResult cmj, LoadSummary load, AnalyticsConfig config)
    {
        var domains = new[] { FromWellness(wellness, config), FromHrv(hrv, config), FromCmj(cmj, config) };
        int unavailable = domains.Count(d => d.Level == DomainLevel.Unavailable);
        int red = domains.Count(d => d.Level == DomainLevel.Red);
        int amberOrRed = domains.Count(d => d.Level is DomainLevel.Amber or DomainLevel.Red);

        ReadinessStatus status =
            unavailable >= 2 ? ReadinessStatus.InsufficientData
            : red >= 1 || amberOrRed >= 2 ? ReadinessStatus.Flag
            : amberOrRed == 1 ? ReadinessStatus.Caution
            : ReadinessStatus.Ready;

        var reasons = domains
            .Where(d => d.Level is DomainLevel.Red or DomainLevel.Amber)
            .OrderByDescending(d => d.Level)
            .Select(d => d.Reason)
            .Concat(load.Flags.Select(DescribeFlag))
            .Concat(domains.Where(d => d.Level == DomainLevel.Context).Select(d => d.Reason))
            .ToList();
        if (status == ReadinessStatus.InsufficientData)
        {
            // If consent is part of the reason, say nothing that hints at it (review rule 17: consent stays voluntary).
            bool consentInvolved = domains.Any(d => d.Availability == MetricAvailability.NotConsented);
            reasons.Insert(0, consentInvolved ? "Readiness status not available" : "Not enough data today for a readiness status");
        }

        var index = status == ReadinessStatus.InsufficientData ? null : BuildIndex(domains, load, config);
        return new ReadinessResult(status, domains, load.Flags, index, reasons);
    }

    private static ReadinessIndexResult BuildIndex(IReadOnlyList<DomainSignal> domains, LoadSummary load, AnalyticsConfig config)
    {
        double cap = config.ReadinessMaxDeviationSd;
        var steps = new List<WaterfallStep>();

        void Add(string key, string label, double weight, double deviation, string unit, string evidence, string metricKey)
        {
            double used = Math.Clamp(deviation, 0, cap);
            decimal penalty = Math.Round((decimal)(weight * used), 1, MidpointRounding.AwayFromZero);
            steps.Add(new WaterfallStep(key, label, weight, used, unit, penalty, evidence, metricKey));
        }

        var wellness = domains.Single(d => d.Domain == ReadinessDomain.Wellness);
        var hrv = domains.Single(d => d.Domain == ReadinessDomain.Hrv);
        var cmj = domains.Single(d => d.Domain == ReadinessDomain.Cmj);
        Add("wellness", "Wellness", config.ReadinessWeightWellness, wellness.BadDirectionDeviation, wellness.Unit, wellness.Reason, MetricCatalog.WellnessZ.Key);
        Add("hrv", "HRV", config.ReadinessWeightHrv, hrv.BadDirectionDeviation, hrv.Unit, hrv.Reason, MetricCatalog.HrvTrend.Key);
        Add("cmj", "CMJ", config.ReadinessWeightCmj, cmj.BadDirectionDeviation, cmj.Unit, cmj.Reason, MetricCatalog.CmjChange.Key);
        // Never reassure about load that isn't being monitored (no consent, or too many missing RPEs).
        string loadEvidence = load.AcwrEwma.Availability == MetricAvailability.NotConsented ? "load: not available"
            : load.IsLowCompliance ? string.Create(Invariant, $"load not assessed: RPE compliance {load.RpeCompliancePct:0}%")
            : load.Flags.Count == 0 ? "no load flags" : string.Join("; ", load.Flags.Select(DescribeFlag));
        Add("load", "Load context", config.ReadinessWeightLoad, load.Flags.Count, "flags", loadEvidence, MetricCatalog.AcwrEwma.Key);

        const decimal start = 100m;
        decimal index = start - steps.Sum(s => s.Penalty);
        if (index < 0)
        {
            // Theoretical minimum is 100 − 102 = −2: show the floor as its own bar so the bars still sum exactly.
            steps.Add(new WaterfallStep("floor", "Index floor (0)", 0, 0, "points", index, "the index never drops below 0", MetricCatalog.ReadinessIndex.Key));
            index = 0;
        }
        return new ReadinessIndexResult(start, steps, index);
    }

    private static DomainSignal Graded(ReadinessDomain domain, double deviation, string unit, AnalyticsConfig config, string reason)
    {
        double bad = Math.Max(0, -deviation);
        var level = bad > config.RedDeviationSd ? DomainLevel.Red
            : bad > config.AmberDeviationSd ? DomainLevel.Amber
            : DomainLevel.Green;
        return new DomainSignal(domain, MetricAvailability.Available, level, deviation, bad, unit, reason);
    }

    private static DomainSignal Unavailable(ReadinessDomain domain, MetricAvailability availability, string unit, HistoryProgress progress)
    {
        string what = domain switch
        {
            ReadinessDomain.Wellness => "Wellness",
            ReadinessDomain.Hrv => "HRV",
            _ => "CMJ",
        };
        string reason = availability switch
        {
            MetricAvailability.BuildingBaseline => $"{what}: building baseline ({progress.Have}/{progress.Need} {progress.Unit})",
            MetricAvailability.NoRecentData => $"{what}: no recent data",
            MetricAvailability.NotConsented => $"{what}: not available",
            _ => $"{what}: n/a",
        };
        return new DomainSignal(domain, availability, DomainLevel.Unavailable, null, 0, unit, reason);
    }

    private static string DescribeFlag(LoadFlag flag) => flag.Kind switch
    {
        LoadFlagKind.RapidIncrease => Wording.Acwr(flag.Value, AcwrMethod.Ewma),
        LoadFlagKind.WeekChange => Wording.WeekChange(flag.Value),
        _ => string.Create(Invariant, $"monotony {flag.Value:0.0} (above the {flag.Threshold:0.0} heuristic)"),
    };
}
