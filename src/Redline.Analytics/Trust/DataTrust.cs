namespace Redline.Analytics.Trust;

/// <summary>
/// One athlete's data-quality shares over the Data Trust window, each 0–100, or null when it doesn't apply (consent off,
/// or nothing was expected).
/// </summary>
/// <param name="CheckInPct">Morning check-ins done ÷ days expected × 100.</param>
/// <param name="RpePct">Sessions with an RPE ÷ sessions attended × 100.</param>
/// <param name="GpsGoodPct">Team sessions with a clean (Good) GPS record ÷ team sessions attended × 100.</param>
public sealed record TrustComponents(double? CheckInPct, double? RpePct, double? GpsGoodPct)
{
    /// <summary>The shares that apply to this athlete.</summary>
    public IEnumerable<double> Available => new[] { CheckInPct, RpePct, GpsGoodPct }.Where(v => v is not null).Select(v => v!.Value);
}

/// <summary>
/// Data Trust (brief §4.8): bad data creates false flags, so data quality is shown next to the numbers. All values are
/// simple shares; the squad score is Redline's own composite [ASSUMPTION: no published standard exists], built so every
/// part can be read off the per-athlete table.
/// </summary>
public static class DataTrust
{
    /// <summary>Compliance % = done ÷ expected × 100 (capped at 100); null when nothing was expected.</summary>
    /// <param name="done">Things done (check-ins, rated sessions, clean GPS sessions).</param>
    /// <param name="expected">Things expected.</param>
    public static double? CompliancePct(int done, int expected) =>
        expected <= 0 ? null : Math.Min(done, expected) / (double)expected * 100;

    /// <summary>Athlete trust = mean of the shares that apply to them; null when none apply.</summary>
    /// <param name="components">The athlete's shares.</param>
    public static double? AthleteScore(TrustComponents components)
    {
        var values = components.Available.ToList();
        return values.Count == 0 ? null : Stats.Mean(values);
    }

    /// <summary>
    /// Squad data-quality score = mean of the athletes' trust scores (athletes with no applicable share are left out),
    /// so each athlete counts once however many data streams they share.
    /// </summary>
    /// <param name="athletes">Every athlete's shares.</param>
    public static double? SquadScore(IEnumerable<TrustComponents> athletes)
    {
        var scores = athletes.Select(AthleteScore).Where(s => s is not null).Select(s => s!.Value).ToList();
        return scores.Count == 0 ? null : Stats.Mean(scores);
    }

    /// <summary>A share is "low" below <see cref="AnalyticsConfig.DataTrustLowSharePct"/> (80% by default).</summary>
    /// <param name="pct">A share, or null.</param>
    /// <param name="config">The cut-off.</param>
    public static bool IsLow(double? pct, AnalyticsConfig config) => pct is { } p && p < config.DataTrustLowSharePct;
}
