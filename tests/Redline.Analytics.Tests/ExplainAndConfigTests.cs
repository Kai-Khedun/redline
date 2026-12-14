using Redline.Analytics.Explain;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using static Redline.Analytics.Tests.TestData;

namespace Redline.Analytics.Tests;

public class MetricCatalogTests
{
    [Fact]
    public void Every_metric_has_a_formula_a_citation_and_a_what_it_does_not_mean_line()
    {
        Assert.Equal(MetricCatalog.All.Count, MetricCatalog.All.Select(m => m.Key).Distinct().Count());
        Assert.All(MetricCatalog.All, m =>
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Name));
            Assert.False(string.IsNullOrWhiteSpace(m.Formula));
            Assert.False(string.IsNullOrWhiteSpace(m.Citation));
            Assert.False(string.IsNullOrWhiteSpace(m.WhatItDoesNotMean));
        });
    }

    [Fact]
    public void Copy_never_claims_to_predict_injury()
    {
        // Guardrail (brief §14.1): no "injury probability", no "risk %", no "do not train".
        foreach (var text in MetricCatalog.All.SelectMany(m => new[] { m.Name, m.Formula, m.WhatItDoesNotMean }))
        {
            Assert.DoesNotContain("probability", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("risk %", text, StringComparison.OrdinalIgnoreCase);
            // "do not train" may only appear as the thing a flag never means.
            Assert.DoesNotContain("do not train", text.Replace("never 'do not train'", ""), StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("not an injury prediction", MetricCatalog.AcwrEwma.WhatItDoesNotMean);
        Assert.Contains("talk to the player", MetricCatalog.ReadinessStatus.WhatItDoesNotMean);
        Assert.Contains("not a prediction", MetricCatalog.ReadinessIndex.WhatItDoesNotMean);
    }
}

public class WordingTests
{
    [Theory]
    [InlineData(-0.5, "within usual range")]
    [InlineData(1.0, "within usual range")]
    [InlineData(-1.5, "below usual")]
    [InlineData(-2.6, "well below usual")]
    [InlineData(1.4, "above usual")]
    [InlineData(2.2, "well above usual")]
    public void Magnitude_words_instead_of_false_precision(double deviation, string expected)
    {
        Assert.Equal(expected, Wording.VersusUsual(deviation));
    }

    [Fact]
    public void Load_and_cmj_phrases()
    {
        Assert.Equal("load rose 38% week-on-week", Wording.WeekChange(38.2));
        Assert.Equal("load fell 12% week-on-week", Wording.WeekChange(-12));
        Assert.Equal("acute load is 1.6× chronic (EWMA)", Wording.Acwr(1.62, AcwrMethod.Ewma));
        Assert.Equal("acute load is 2.3× chronic (uncoupled rolling)", Wording.Acwr(2.3, AcwrMethod.UncoupledRolling));

        CmjResult Cmj(double? deviation, bool noise) => new(MetricAvailability.Available, new(6, 2, "tests"), Day(1), 38, 40, 1, 1, -2, -5,
            deviation, 1, 0.3, noise, !noise, null, null);
        Assert.Equal("possible small decrease in CMJ", Wording.Cmj(Cmj(-0.8, false)));
        Assert.Equal("decrease in CMJ", Wording.Cmj(Cmj(-1.4, false)));
        Assert.Equal("increase in CMJ", Wording.Cmj(Cmj(1.4, false)));
        Assert.Equal("clear decrease in CMJ", Wording.Cmj(Cmj(-2.4, false)));
        Assert.Equal("CMJ change within noise", Wording.Cmj(Cmj(-1.4, true)));
        Assert.Equal("CMJ change within noise", Wording.Cmj(Cmj(null, false)));
    }
}

public class AnalyticsConfigTests
{
    [Fact]
    public void Defaults_come_from_analytics_defaults()
    {
        var config = AnalyticsConfig.Default;
        Assert.Equal(AnalyticsDefaults.HsrThresholdMs, config.HsrThresholdMs);
        Assert.Equal(AnalyticsDefaults.ChronicWindowDays, config.ChronicWindowDays);
        Assert.Equal(AnalyticsDefaults.ReadinessWeightLoad, config.ReadinessWeightLoad);
        Assert.All(AnalyticsDefaults.All, d => Assert.Equal(d.Value, config.Get(d.Key)));
    }

    [Fact]
    public void Overrides_apply_and_bad_keys_or_values_are_rejected()
    {
        var config = AnalyticsConfig.FromOverrides(new Dictionary<string, double> { [ConfigKeys.GpsHsrThresholdMs] = 5.56 });
        Assert.Equal(5.56, config.HsrThresholdMs); // UEFA/FIFA 20 km/h
        Assert.Equal(AnalyticsDefaults.SprintThresholdMs, config.SprintThresholdMs);

        Assert.Throws<ArgumentException>(() => AnalyticsConfig.FromOverrides(new Dictionary<string, double> { ["Gps.Typo"] = 1 }));
        Assert.Throws<ArgumentException>(() => AnalyticsConfig.FromOverrides(new Dictionary<string, double> { [ConfigKeys.WellnessSdFloor] = double.NaN }));
    }

    [Fact]
    public void Every_typed_property_reads_its_own_key()
    {
        // Give every key a distinct but still valid value, then check each property returns its own key's value.
        var ints = new Dictionary<string, double>
        {
            [ConfigKeys.LoadAcuteWindowDays] = 5, [ConfigKeys.LoadChronicWindowDays] = 27, [ConfigKeys.LoadMinChronicHistoryDays] = 30,
            [ConfigKeys.LoadImputationWindowDays] = 29, [ConfigKeys.WellnessBaselineDays] = 31, [ConfigKeys.WellnessMinBaselineEntries] = 13,
            [ConfigKeys.HrvRollingDays] = 8, [ConfigKeys.HrvMinValuesInRollingWindow] = 4, [ConfigKeys.HrvBaselineDays] = 61,
            [ConfigKeys.HrvMinBaselineValues] = 33, [ConfigKeys.CmjMinBaselineSessions] = 3, [ConfigKeys.CmjBaselineWindowTests] = 9,
            [ConfigKeys.CmjRtpReferenceTests] = 5, [ConfigKeys.CmjMaxAgeDays] = 10, [ConfigKeys.GrowthMinIntervalDays] = 70,
            [ConfigKeys.RtpExposureWindowDays] = 15, [ConfigKeys.RtpMatchDemandMatches] = 6, [ConfigKeys.RtpFullMatchMinMinutes] = 76, [ConfigKeys.RtpFallbackMatchMinMinutes] = 61,
            [ConfigKeys.TrustWindowDays] = 27,
        };
        var overrides = AnalyticsDefaults.All
            .Select((d, i) => (d.Key, Value: ints.TryGetValue(d.Key, out double v) ? v : d.Value + (i + 1) * 1e-4))
            .ToDictionary(x => x.Key, x => x.Value);
        var c = AnalyticsConfig.FromOverrides(overrides);
        var expected = new (string Key, double Actual)[]
        {
            (ConfigKeys.GpsHsrThresholdMs, c.HsrThresholdMs), (ConfigKeys.GpsHsrMinDwellS, c.HsrMinDwellS),
            (ConfigKeys.GpsSprintThresholdMs, c.SprintThresholdMs), (ConfigKeys.GpsSprintMinDwellS, c.SprintMinDwellS),
            (ConfigKeys.GpsAccelThresholdMs2, c.AccelThresholdMs2), (ConfigKeys.GpsDecelThresholdMs2, c.DecelThresholdMs2),
            (ConfigKeys.GpsAccelMinDurationS, c.AccelMinDurationS), (ConfigKeys.GpsMaxPlausibleSpeedMs, c.MaxPlausibleSpeedMs),
            (ConfigKeys.LoadAcuteWindowDays, c.AcuteWindowDays), (ConfigKeys.LoadChronicWindowDays, c.ChronicWindowDays),
            (ConfigKeys.LoadMinChronicHistoryDays, c.MinChronicHistoryDays), (ConfigKeys.LoadAcwrTypicalRangeLow, c.AcwrTypicalRangeLow),
            (ConfigKeys.LoadAcwrTypicalRangeHigh, c.AcwrTypicalRangeHigh), (ConfigKeys.LoadAcwrReviewThreshold, c.AcwrReviewThreshold),
            (ConfigKeys.LoadWeekChangeReviewPct, c.WeekChangeReviewPct), (ConfigKeys.LoadMonotonyHeuristicThreshold, c.MonotonyHeuristicThreshold),
            (ConfigKeys.LoadMinRpeCompliancePct, c.MinRpeCompliancePct), (ConfigKeys.LoadImputationWindowDays, c.ImputationWindowDays),
            (ConfigKeys.WellnessBaselineDays, c.WellnessBaselineDays), (ConfigKeys.WellnessMinBaselineEntries, c.WellnessMinBaselineEntries),
            (ConfigKeys.WellnessSdFloor, c.WellnessSdFloor), (ConfigKeys.HrvRollingDays, c.HrvRollingDays),
            (ConfigKeys.HrvMinValuesInRollingWindow, c.HrvMinValuesInRollingWindow), (ConfigKeys.HrvBaselineDays, c.HrvBaselineDays),
            (ConfigKeys.HrvMinBaselineValues, c.HrvMinBaselineValues), (ConfigKeys.HrvSwcFractionOfCv, c.HrvSwcFractionOfCv),
            (ConfigKeys.CmjMinBaselineSessions, c.CmjMinBaselineSessions), (ConfigKeys.CmjBaselineWindowTests, c.CmjBaselineWindowTests),
            (ConfigKeys.CmjRtpReferenceTests, c.CmjRtpReferenceTests), (ConfigKeys.CmjMaxAgeDays, c.CmjMaxAgeDays),
            (ConfigKeys.CmjSdFloorPct, c.CmjSdFloorPct), (ConfigKeys.StatsSwcIndividualFactor, c.SwcIndividualFactor),
            (ConfigKeys.ReadinessAmberDeviationSd, c.AmberDeviationSd), (ConfigKeys.ReadinessRedDeviationSd, c.RedDeviationSd),
            (ConfigKeys.ReadinessMaxDeviationSd, c.ReadinessMaxDeviationSd), (ConfigKeys.ReadinessWeightWellness, c.ReadinessWeightWellness),
            (ConfigKeys.ReadinessWeightHrv, c.ReadinessWeightHrv), (ConfigKeys.ReadinessWeightCmj, c.ReadinessWeightCmj),
            (ConfigKeys.ReadinessWeightLoad, c.ReadinessWeightLoad),
            (ConfigKeys.GrowthRapidGrowthCmPerYear, c.RapidGrowthCmPerYear), (ConfigKeys.GrowthMinIntervalDays, c.GrowthMinIntervalDays),
            (ConfigKeys.RtpExposureWindowDays, c.RtpExposureWindowDays), (ConfigKeys.RtpMatchDemandMatches, c.RtpMatchDemandMatches),
            (ConfigKeys.RtpFullMatchMinMinutes, c.RtpFullMatchMinMinutes), (ConfigKeys.RtpFallbackMatchMinMinutes, c.RtpFallbackMatchMinMinutes),
            (ConfigKeys.TrustWindowDays, c.DataTrustWindowDays),
            (ConfigKeys.TrustLowSharePct, c.DataTrustLowSharePct),
        };
        Assert.All(expected, e => Assert.Equal(overrides[e.Key], e.Actual, 9));
    }

    [Theory]
    [InlineData("Load.ChronicWindowDays", 42)]        // longer than the 28-day minimum history: would crash the ratio
    [InlineData("Load.MinChronicHistoryDays", 21)]    // the uncoupled ratio needs 4 weeks
    [InlineData("Load.AcwrTypicalRangeHigh", 1.6)]    // above the review marker
    [InlineData("Wellness.MinBaselineEntries", 1)]    // a sample SD needs two values
    [InlineData("Wellness.SdFloor", 0)]
    [InlineData("Readiness.RedDeviationSd", 0.5)]     // red below amber
    [InlineData("Readiness.WeightHrv", -1)]
    [InlineData("Gps.SprintThresholdMs", 5.0)]        // sprint below HSR
    [InlineData("Gps.DecelThresholdMs2", 3.0)]        // decel must be negative
    [InlineData("Cmj.MinBaselineSessions", 1)]
    [InlineData("Load.MinRpeCompliancePct", 120)]
    [InlineData("Hrv.BaselineDays", 5)]               // shorter than the 7-day rolling window
    [InlineData("Gps.AccelMinDurationS", 0)]
    public void Out_of_range_overrides_are_rejected_with_a_clear_message(string key, double value)
    {
        var ex = Assert.Throws<ArgumentException>(() => AnalyticsConfig.FromOverrides(new Dictionary<string, double> { [key] = value }));
        Assert.StartsWith("Invalid thresholds:", ex.Message);
    }
}

public class StatsTests
{
    [Fact]
    public void Mean_sample_sd_and_median_by_hand()
    {
        // 2, 4, 4, 4, 5, 5, 7, 9: mean 5; Σ(x − 5)² = 32; sample SD = √(32 / 7) = 2.1381; median (4 + 5) / 2 = 4.5.
        double[] values = [2, 4, 4, 4, 5, 5, 7, 9];
        Assert.Equal(5, Stats.Mean(values));
        Assert.Equal(2.1381, Stats.SampleSd(values), 4);
        Assert.Equal(4.5, Stats.Median(values));
        Assert.Equal(4, Stats.Median([9, 4, 2]));
    }

    [Fact]
    public void Empty_or_single_inputs_are_rejected_instead_of_returning_nan()
    {
        Assert.Throws<ArgumentException>(() => Stats.Mean([]));
        Assert.Throws<ArgumentException>(() => Stats.SampleSd([1]));
        Assert.Throws<ArgumentException>(() => Stats.Median([]));
    }

    [Fact]
    public void History_progress_counts_what_is_left()
    {
        var progress = new HistoryProgress(13, 28, "days");
        Assert.False(progress.IsMet);
        Assert.Equal(15, progress.Remaining); // "acute vs chronic load unlocks in 15 days"
        Assert.Equal(0, new HistoryProgress(30, 28, "days").Remaining);
    }
}
