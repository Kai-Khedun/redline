namespace Redline.Analytics.Tests;

/// <summary>
/// Phase 1 only holds configuration defaults. These tests pin the unit conversions and the λ values
/// so a later change cannot silently break them. Metric tests arrive with the Phase 2 engine.
/// </summary>
public class AnalyticsDefaultsTests
{
    [Theory]
    // Hand-calculated: km/h ÷ 3.6 = m/s.
    [InlineData(19.8, AnalyticsDefaults.HsrThresholdMs)]   // 19.8 / 3.6 = 5.5
    [InlineData(25.2, AnalyticsDefaults.SprintThresholdMs)] // 25.2 / 3.6 = 7.0
    [InlineData(43.2, AnalyticsDefaults.MaxPlausibleSpeedMs)] // 43.2 / 3.6 = 12.0
    public void Speed_thresholds_are_the_documented_km_per_h_values_in_m_per_s(double kmh, double ms)
    {
        Assert.Equal(ms, kmh / AnalyticsDefaults.KmhPerMs, 12);
    }

    [Theory]
    // λ = 2 / (N + 1): acute N = 7 → 2/8 = 0.25; chronic N = 28 → 2/29 = 0.068965…
    [InlineData(AnalyticsDefaults.AcuteWindowDays, 0.25)]
    [InlineData(AnalyticsDefaults.ChronicWindowDays, 0.0689655172)]
    public void Ewma_decay_constants_match_williams_2017(int windowDays, double expectedLambda)
    {
        Assert.Equal(expectedLambda, 2.0 / (windowDays + 1), 9);
    }

    [Fact]
    public void Acwr_bands_are_ordered_and_the_review_marker_is_above_the_typical_range()
    {
        Assert.True(AnalyticsDefaults.AcwrTypicalRangeLow < AnalyticsDefaults.AcwrTypicalRangeHigh);
        Assert.True(AnalyticsDefaults.AcwrTypicalRangeHigh < AnalyticsDefaults.AcwrReviewThreshold);
    }

    [Fact]
    public void Minimum_history_rules_match_the_brief()
    {
        Assert.Equal(28, AnalyticsDefaults.MinChronicHistoryDays);
        Assert.Equal(14, AnalyticsDefaults.WellnessMinBaselineEntries);
        Assert.Equal(3, AnalyticsDefaults.HrvMinValuesInRollingWindow);
        Assert.Equal(2, AnalyticsDefaults.CmjMinBaselineSessions);
        Assert.Equal(0.3, AnalyticsDefaults.WellnessSdFloor);
    }

    [Fact]
    public void Configuration_keys_are_unique_and_values_match_the_constants()
    {
        var keys = AnalyticsDefaults.All.Select(d => d.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(AnalyticsDefaults.HsrThresholdMs, AnalyticsDefaults.All.Single(d => d.Key == "Gps.HsrThresholdMs").Value);
        Assert.Equal(AnalyticsDefaults.ReadinessWeightCmj, AnalyticsDefaults.All.Single(d => d.Key == "Readiness.WeightCmj").Value);
        Assert.All(AnalyticsDefaults.All, d => Assert.False(string.IsNullOrWhiteSpace(d.Description)));
    }
}
