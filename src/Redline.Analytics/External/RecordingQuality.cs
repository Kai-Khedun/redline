namespace Redline.Analytics.External;

/// <summary>How far a vest recording can be trusted.</summary>
public enum RecordingGrade
{
    /// <summary>Complete, or as good as.</summary>
    Good,
    /// <summary>Short signal gaps: the totals are usable but a little low.</summary>
    Fair,
    /// <summary>A lot is missing: the totals are too low to use.</summary>
    Poor,
}

/// <summary>What share of a vest recording has positions.</summary>
/// <param name="SessionMin">Minutes recorded, without breaks.</param>
/// <param name="LostShare">Share of those minutes without a usable position (0–1).</param>
/// <param name="Grade">Good, Fair or Poor.</param>
public sealed record RecordingCoverage(double SessionMin, double LostShare, RecordingGrade Grade);

/// <summary>Tells a complete vest recording from one with holes in it. A hole hides running, so totals can only be too low.</summary>
public static class RecordingQuality
{
    /// <summary>
    /// session = last − first − Σ breaks (gaps of more than 5 minutes); lost share = 1 − tracked / session.
    /// Good below 1%, Fair from 1%, Poor from 10%. That signal quality should be reported with the numbers is from
    /// Malone et al. 2017 (IJSPP 12(S2):S2-18–S2-26); the limits themselves are our assumption
    /// (<see cref="AnalyticsDefaults.VestFairLostShare"/>, <see cref="AnalyticsDefaults.VestPoorLostShare"/>).
    /// </summary>
    /// <param name="fixes">The recording's cleaned fixes in time order.</param>
    /// <param name="trackedMin">Minutes with usable positions (<see cref="ExternalLoadResult.TrackedMinutes"/>).</param>
    public static RecordingCoverage Of(IReadOnlyList<LocalFix> fixes, double trackedMin)
    {
        if (fixes.Count < 2)
        {
            return new RecordingCoverage(0, 1, RecordingGrade.Poor);
        }
        double breaksS = fixes.Zip(fixes.Skip(1), (a, b) => b.TimeS - a.TimeS).Where(gap => gap > AnalyticsDefaults.VestBreakGapS).Sum();
        double sessionMin = (fixes[^1].TimeS - fixes[0].TimeS - breaksS) / 60;
        double lost = sessionMin > 0 ? Math.Clamp(1 - trackedMin / sessionMin, 0, 1) : 1;
        var grade = lost >= AnalyticsDefaults.VestPoorLostShare ? RecordingGrade.Poor
            : lost >= AnalyticsDefaults.VestFairLostShare ? RecordingGrade.Fair
            : RecordingGrade.Good;
        return new RecordingCoverage(sessionMin, lost, grade);
    }
}
