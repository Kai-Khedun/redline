using Redline.Analytics;
using Redline.Analytics.Readiness;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Seeder.Generation;
using Redline.Seeder.Model;

namespace Redline.Seeder.Tests;

/// <summary>
/// Regression from the Phase 2 review: consent is checked at request time, not at the analysed day, and every consent
/// category gates its own data (POPIA s11: a withdrawal takes effect immediately, also for past days).
/// </summary>
public class ConsentGatingTests
{
    private static SeedDataset Data => Generated.Default;

    private static AthleteDaySnapshot AnalyseWith(Athlete athlete, IEnumerable<ConsentRecord> consents, DateOnly analysed, DateOnly requestDay)
    {
        var input = AnalyticsInputMapper.ForAthlete(
            athlete,
            Data.Participations.Where(p => p.Athlete == athlete),
            Data.WellnessEntries.Where(w => w.Athlete == athlete),
            Data.HrvReadings.Where(h => h.Athlete == athlete),
            Data.CmjTests.Where(c => c.Athlete == athlete),
            Data.BaselineTests.Where(b => b.Athlete == athlete),
            consents,
            analysed,
            requestDay);
        return AthleteDay.Analyse(input, analysed, AnalyticsConfig.Default);
    }

    private static ConsentRecord Withdrawal(Athlete athlete, ConsentType type, DateOnly on) => new()
    {
        Athlete = athlete,
        ConsentType = type,
        Granted = false,
        Version = "2026.1",
        TimestampUtc = on.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc),
        GivenBy = ConsentGivenBy.Self,
    };

    [Fact]
    public void Withdrawing_hrv_and_wellness_consent_hides_past_days_too()
    {
        var thabo = Data.AthletesByKey[Roster.Thabo];
        var consents = Data.ConsentRecords.Where(c => c.Athlete == thabo).ToList();
        DateOnly pastDay = Data.AsOfDate.AddDays(-10);

        // Before the withdrawal, a past day is analysed normally.
        Assert.Equal(MetricAvailability.Available, AnalyseWith(thabo, consents, pastDay, Data.AsOfDate).Wellness.Availability);

        // Withdrawn today: the same past day can no longer be computed from that data.
        consents.Add(Withdrawal(thabo, ConsentType.HrvWellness, Data.AsOfDate));
        var day = AnalyseWith(thabo, consents, pastDay, Data.AsOfDate);
        Assert.Equal(MetricAvailability.NotConsented, day.Wellness.Availability);
        Assert.Equal(MetricAvailability.NotConsented, day.Hrv.Availability);
        Assert.Equal(MetricAvailability.Available, day.Load.AcwrEwma.Availability); // other categories are unaffected
    }

    [Fact]
    public void Withdrawing_performance_consent_hides_session_rpe_and_jump_tests()
    {
        var sipho = Data.AthletesByKey[Roster.Sipho];
        var consents = Data.ConsentRecords.Where(c => c.Athlete == sipho).ToList();
        consents.Add(Withdrawal(sipho, ConsentType.GpsPerformance, Data.AsOfDate));

        var day = AnalyseWith(sipho, consents, Data.AsOfDate.AddDays(-3), Data.AsOfDate);
        Assert.Equal(MetricAvailability.NotConsented, day.Load.AcwrEwma.Availability);
        Assert.Empty(day.Load.Flags);
        Assert.Equal(MetricAvailability.NotConsented, day.Cmj.Availability);
        Assert.Equal(MetricAvailability.Available, day.Wellness.Availability);
    }
    [Fact]
    public void A_guardians_yes_lapses_when_the_athlete_turns_18_until_they_choose_for_themselves()
    {
        var kayden = Data.AthletesByKey[Roster.Kayden];
        var consents = Data.ConsentRecords.Where(c => c.Athlete == kayden).ToList();
        Assert.All(consents.Where(c => c.Granted), c => Assert.Equal(ConsentGivenBy.Guardian, c.GivenBy));
        DateOnly birthday18 = kayden.DateOfBirth.AddYears(18);    // 2027-05-14
        DateOnly analysed = Data.AsOfDate;

        // The day before he turns 18 his guardian's "yes" counts; on his birthday it no longer does.
        Assert.True(AnalyticsInputMapper.HasConsent(consents, ConsentType.HrvWellness, birthday18.AddDays(-1), isMinor: true));
        Assert.False(AnalyticsInputMapper.HasConsent(consents, ConsentType.HrvWellness, birthday18, isMinor: false));
        Assert.Equal(MetricAvailability.NotConsented, AnalyseWith(kayden, consents, analysed, birthday18).Wellness.Availability);

        // His own "yes" as an adult switches it back on.
        consents.Add(new ConsentRecord
        {
            Athlete = kayden, ConsentType = ConsentType.HrvWellness, Granted = true, Version = "2026.1",
            TimestampUtc = birthday18.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc), GivenBy = ConsentGivenBy.Self,
        });
        Assert.True(AnalyticsInputMapper.HasConsent(consents, ConsentType.HrvWellness, birthday18, isMinor: false));
        Assert.NotEqual(MetricAvailability.NotConsented, AnalyseWith(kayden, consents, analysed, birthday18).Wellness.Availability);
    }

    [Fact]
    public void A_minors_own_yes_and_an_adults_guardian_yes_never_count()
    {
        var self = new ConsentRecord { ConsentType = ConsentType.Research, Granted = true, Version = "2026.1", GivenBy = ConsentGivenBy.Self };
        var guardian = new ConsentRecord { ConsentType = ConsentType.Research, Granted = true, Version = "2026.1", GivenBy = ConsentGivenBy.Guardian };
        Assert.False(AnalyticsInputMapper.IsActiveGrant(self, isMinor: true));
        Assert.True(AnalyticsInputMapper.IsActiveGrant(guardian, isMinor: true));
        Assert.True(AnalyticsInputMapper.IsActiveGrant(self, isMinor: false));
        Assert.False(AnalyticsInputMapper.IsActiveGrant(guardian, isMinor: false));
        Assert.False(AnalyticsInputMapper.IsActiveGrant(null, isMinor: false));
    }
}
