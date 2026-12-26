using System.Globalization;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;

namespace Redline.Analytics.Explain;

/// <summary>
/// The same findings as <see cref="Wording"/>, in words a player or coach would use: no abbreviations, no z-scores. It
/// says what changed, never why, and never tells anyone to rest or train (brief §14). Wellness and heart-rate
/// variability carry no numbers at all, so every role may read these sentences.
/// </summary>
public static class PlainWords
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>One short sentence for a readiness area.</summary>
    /// <param name="signal">The area's level and availability.</param>
    /// <param name="cmj">The jump result behind the jump area (for its percentage).</param>
    public static string Area(DomainSignal signal, CmjResult cmj) => signal.Domain switch
    {
        ReadinessDomain.Wellness => Level(signal, "Morning answers", "lower than usual", "much lower than usual", asUsual: "as usual or better"),
        ReadinessDomain.Hrv => Level(signal, "Heart-rate variability", "below normal", "well below normal"),
        _ => signal.Level == DomainLevel.Unavailable ? Level(signal, "Jump tests", "", "") : Jump(cmj),
    };

    /// <summary>Green means "not below usual". For heart-rate variability that is also "not above"; for the others it can be better than usual.</summary>
    private static string Level(DomainSignal signal, string what, string low, string veryLow, string asUsual = "as usual") => signal.Level switch
    {
        DomainLevel.Green => $"{what} {asUsual}",
        DomainLevel.Amber => $"{what} {low}",
        DomainLevel.Red => $"{what} {veryLow}",
        DomainLevel.Context => $"{what} above normal, worth a question",
        _ => signal.Availability == MetricAvailability.BuildingBaseline ? $"{what}: still learning what's normal" : $"{what}: not available",
    };

    /// <summary>
    /// "Jumping 4.5% lower than in recent tests", or "about the same" when the change is within the test's noise. It says
    /// "recent tests", not "usual": after an injury the recent tests are not the player's usual level.
    /// </summary>
    /// <param name="cmj">A jump result with a baseline.</param>
    public static string Jump(CmjResult cmj) =>
        cmj.ChangePct is not double pct || cmj.IsWithinNoise
            ? "Jumping about the same as in recent tests"
            : string.Create(Invariant, $"Jumping {Math.Abs(pct):0.0}% {(pct < 0 ? "lower" : "higher")} than in recent tests");

    /// <summary>A load flag: "Training about 1.6 times the usual amount", "More than double last week's training", …</summary>
    /// <param name="flag">The flag and its value.</param>
    public static string Training(LoadFlag flag) => flag.Kind switch
    {
        LoadFlagKind.RapidIncrease => string.Create(Invariant, $"Training about {flag.Value:0.0} times the usual amount"),
        LoadFlagKind.WeekChange => flag.Value >= 100
            ? "More than double last week's training"
            : string.Create(Invariant, $"Training {(flag.Value >= 0 ? "up" : "down")} {Math.Abs(flag.Value):0}% on last week"),
        _ => "Very similar training every day",
    };

    /// <summary>A player's training against what they are used to, in one sentence, by the typical range of the acute vs chronic chart.</summary>
    /// <param name="load">Today's load.</param>
    public static string TrainingNow(LoadSummary load)
    {
        if (load.AcwrEwma.Availability == MetricAvailability.BuildingBaseline)
        {
            return "Training: still learning what's normal";
        }
        if (load.AcwrEwma.Availability != MetricAvailability.Available)
        {
            return "Training: not available";
        }
        if (load.IsLowCompliance)
        {
            return "Training: too few ratings to compare";
        }
        if (load.Flags.FirstOrDefault(f => f.Kind == LoadFlagKind.RapidIncrease) is { } rapid)
        {
            return Training(rapid);
        }
        return load.AcwrEwma.Band switch
        {
            AcwrBand.BelowTypical => "Training less than usual",
            AcwrBand.Typical => "Training about as much as usual",
            _ => "Training more than usual",
        };
    }

    /// <summary>The squad's training against what it is used to, by the same typical range as the acute vs chronic chart.</summary>
    /// <param name="ratio">Squad acute ÷ chronic load (EWMA), or null while history is building.</param>
    /// <param name="config">Typical range.</param>
    public static string SquadTraining(double? ratio, AnalyticsConfig config) =>
        ratio is not double r ? "Not enough history yet" : r > config.AcwrTypicalRangeHigh ? "More than usual" : r < config.AcwrTypicalRangeLow ? "Less than usual" : "About normal";

    /// <summary>
    /// How hard a session is meant to be, by the verbal anchors of the session-RPE scale (Foster et al. 2001, J Strength
    /// Cond Res 15(1):109–115): 0 rest, 1 very, very easy, 2 easy, 3 moderate, 4 somewhat hard, 5–6 hard, 7+ very hard.
    /// </summary>
    /// <param name="rpe">Intended rating, 0–10.</param>
    public static string Effort(int rpe) => rpe switch
    {
        <= 0 => "rest", 1 => "very, very easy", 2 => "easy", 3 => "moderate", 4 => "somewhat hard", 5 or 6 => "hard", _ => "very hard",
    };

    /// <summary>One line on what to do with a status: always a conversation, never an instruction to rest or train.</summary>
    /// <param name="status">Today's status.</param>
    /// <param name="firstName">The player's first name.</param>
    public static string Verdict(ReadinessStatus status, string firstName) => status switch
    {
        ReadinessStatus.Flag => $"Talk to {firstName} today",
        ReadinessStatus.Caution => $"Keep an eye on {firstName}",
        ReadinessStatus.Ready => $"Nothing measured is clearly below {firstName}'s normal today",
        _ => $"Not enough data yet to say how {firstName} is doing",
    };

    /// <summary>The same line for the player reading about themselves.</summary>
    public static string VerdictForPlayer(ReadinessStatus status) => status switch
    {
        ReadinessStatus.Flag => "Worth a chat with the staff today",
        ReadinessStatus.Caution => "A bit below your usual today",
        ReadinessStatus.Ready => "Nothing measured is clearly below your normal today",
        _ => "Not enough data yet to compare with your normal",
    };
}
