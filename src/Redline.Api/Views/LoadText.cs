using Redline.Analytics.Explain;
using Redline.Analytics.Load;

namespace Redline.Api.Views;

/// <summary>Load flags as text (the engine's own wording).</summary>
public static class LoadText
{
    public static string Describe(LoadFlag flag) => flag.Kind switch
    {
        LoadFlagKind.RapidIncrease => Wording.Acwr(flag.Value, AcwrMethod.Ewma),
        LoadFlagKind.WeekChange => Wording.WeekChange(flag.Value),
        _ => FormattableString.Invariant($"monotony {flag.Value:0.0} (above the {flag.Threshold:0.0} heuristic)"),
    };
}
