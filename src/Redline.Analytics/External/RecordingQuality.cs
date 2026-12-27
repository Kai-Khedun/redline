namespace Redline.Analytics.External;

/// <summary>How far a vest recording can be trusted.</summary>
public enum RecordingGrade
{
    /// <summary>Complete, or as good as.</summary>
    Good,
    /// <summary>Some of it is missing, or there is a long break nobody can vouch for: usable, but the totals may be too low.</summary>
    Fair,
    /// <summary>A lot is missing: the totals are too low to use.</summary>
    Poor,
}

/// <summary>What share of a vest recording has positions.</summary>
/// <param name="SessionMin">Minutes recorded, without breaks.</param>
/// <param name="BreakMin">Minutes in gaps of more than five minutes. Half-time or a long signal loss: the file can't tell.</param>
/// <param name="LostShare">Share of the session's readings that are missing (0–1), including the short gaps that were bridged.</param>
/// <param name="Grade">Good, Fair or Poor.</param>
public sealed record RecordingCoverage(double SessionMin, double BreakMin, double LostShare, RecordingGrade Grade);

/// <summary>
/// Tells a complete vest recording from one with holes in it. A hole hides running, so it makes totals too low. This only
/// counts missing readings: how many satellites there were, and how well placed (HDOP), isn't checked.
/// </summary>
public static class RecordingQuality
{
    /// <summary>
    /// session = last − first − Σ breaks (gaps of more than 5 minutes); lost share = 1 − readings / (session × rate), where
    /// readings are counted as the intervals between them. Good below 1%, Fair from 1% or with a break, Poor from 10%.
    /// That signal quality should be reported with the numbers is from Malone et al. 2017 (IJSPP 12(S2):S2-18–S2-26); the
    /// limits themselves are our assumption
    /// (<see cref="AnalyticsDefaults.VestFairLostShare"/>, <see cref="AnalyticsDefaults.VestPoorLostShare"/>).
    /// </summary>
    /// <param name="fixes">The recording's cleaned fixes in time order.</param>
    /// <param name="sampleRateHz">Readings per second the vest records.</param>
    public static RecordingCoverage Of(IReadOnlyList<LocalFix> fixes, double sampleRateHz)
    {
        if (fixes.Count < 2)
        {
            return new RecordingCoverage(0, 0, 1, RecordingGrade.Poor);
        }
        var breaksS = fixes.Zip(fixes.Skip(1), (a, b) => b.TimeS - a.TimeS).Where(gap => gap > AnalyticsDefaults.VestBreakGapS).ToList();
        double sessionS = fixes[^1].TimeS - fixes[0].TimeS - breaksS.Sum();
        int readings = fixes.Count - 1 - breaksS.Count;
        double lost = sessionS > 0 ? Math.Clamp(1 - readings / (sessionS * sampleRateHz), 0, 1) : 1;
        var grade = lost >= AnalyticsDefaults.VestPoorLostShare ? RecordingGrade.Poor
            : lost >= AnalyticsDefaults.VestFairLostShare || breaksS.Count > 0 ? RecordingGrade.Fair
            : RecordingGrade.Good;
        return new RecordingCoverage(sessionS / 60, breaksS.Sum() / 60, lost, grade);
    }
}
