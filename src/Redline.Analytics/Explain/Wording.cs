using System.Globalization;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;

namespace Redline.Analytics.Explain;

/// <summary>
/// Plain-language magnitude words instead of false precision (Buchheit-style; brief §5.10).
/// Neutral wording: it reports what was measured or self-reported and never infers emotion or stress.
/// </summary>
public static class Wording
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>
    /// A deviation from the athlete's usual, in SD units (negative = worse): |d| ≤ 1 "within usual range";
    /// 1–2 "below/above usual"; &gt; 2 "well below/above usual".
    /// </summary>
    /// <param name="deviation">Deviation in SD (or SWC) units, negative = worse than usual.</param>
    public static string VersusUsual(double deviation)
    {
        double magnitude = Math.Abs(deviation);
        if (magnitude <= 1)
        {
            return "within usual range";
        }
        string direction = deviation < 0 ? "below" : "above";
        return magnitude > 2 ? $"well {direction} usual" : $"{direction} usual";
    }

    /// <summary>"Possible small decrease in CMJ", "clear decrease in CMJ", or "change within noise".</summary>
    /// <param name="cmj">A CMJ result with a baseline.</param>
    public static string Cmj(CmjResult cmj)
    {
        if (cmj.DeviationSd is not double deviation || cmj.IsWithinNoise)
        {
            return "CMJ change within noise";
        }
        string direction = deviation < 0 ? "decrease" : "increase";
        return Math.Abs(deviation) > 2 ? $"clear {direction} in CMJ" : $"possible small {direction} in CMJ";
    }

    /// <summary>"Load rose 38% week-on-week" / "load fell 12% week-on-week".</summary>
    /// <param name="changePct">Week-on-week change, %.</param>
    public static string WeekChange(double changePct) =>
        string.Create(Invariant, $"load {(changePct >= 0 ? "rose" : "fell")} {Math.Abs(changePct):0}% week-on-week");

    /// <summary>"Acute load is 1.6× chronic (EWMA)". The method is always named.</summary>
    /// <param name="ratio">The ratio.</param>
    /// <param name="method">How it was computed.</param>
    public static string Acwr(double ratio, AcwrMethod method) =>
        string.Create(Invariant, $"acute load is {ratio:0.0}× chronic ({(method == AcwrMethod.Ewma ? "EWMA" : "uncoupled rolling")})");
}
