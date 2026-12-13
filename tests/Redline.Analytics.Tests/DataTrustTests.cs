using Redline.Analytics.Trust;

namespace Redline.Analytics.Tests;

/// <summary>Data Trust shares and scores (brief §4.8). Hand-calculated.</summary>
public class DataTrustTests
{
    [Fact]
    public void Compliance_is_done_over_expected_capped_at_100_and_null_when_nothing_was_expected()
    {
        Assert.Equal(75.0, DataTrust.CompliancePct(21, 28));        // 21 / 28 = 0.75
        Assert.Equal(100.0, DataTrust.CompliancePct(30, 28));       // two entries on one day can't make it 107 %
        Assert.Null(DataTrust.CompliancePct(0, 0));
    }

    [Fact]
    public void The_squad_score_averages_each_athletes_own_mean_so_everyone_counts_once()
    {
        TrustComponents[] squad =
        [
            new(100, 90, 80),       // mean 90
            new(null, 70, null),    // wellness and GPS not shared: mean of what applies = 70
            new(null, null, null),  // nothing applies: left out
        ];
        Assert.Equal(90.0, DataTrust.AthleteScore(squad[0]));
        Assert.Equal(70.0, DataTrust.AthleteScore(squad[1]));
        Assert.Null(DataTrust.AthleteScore(squad[2]));
        Assert.Equal(80.0, DataTrust.SquadScore(squad));            // (90 + 70) / 2
        Assert.Null(DataTrust.SquadScore([new TrustComponents(null, null, null)]));
    }

    [Fact]
    public void Low_is_below_80_percent_by_default()
    {
        var config = AnalyticsConfig.Default;
        Assert.True(DataTrust.IsLow(79.9, config));
        Assert.False(DataTrust.IsLow(80.0, config));
        Assert.False(DataTrust.IsLow(null, config));
    }
}
