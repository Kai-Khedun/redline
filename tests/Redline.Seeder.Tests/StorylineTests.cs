using Redline.Analytics;
using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;
using Redline.Analytics.Wellness;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Seeder.Generation;
using Redline.Seeder.Model;
using Xunit.Abstractions;

namespace Redline.Seeder.Tests;

/// <summary>The four demo storylines (brief §3) must be visible in the generated data, measured by the real engine.</summary>
public class StorylineTests(ITestOutputHelper output)
{
    private static SeedDataset Data => Generated.Default;
    private static DateOnly AsOf => Data.AsOfDate;
    private static Athlete Get(string key) => Data.AthletesByKey[key];

    // ------------------------------------------------------------ 1. Sipho: load spike after five weeks on the bench

    [Fact]
    public void Sipho_was_benched_for_five_weeks_then_started_twice_in_five_days()
    {
        var sipho = Get(Roster.Sipho);
        var matchMinutes = Data.Participations
            .Where(p => p.Athlete == sipho && p.Session.Type == SessionType.Match)
            .ToDictionary(p => p.Session.Date, p => p.DurationMin);

        var benchMatches = Data.Sessions.Where(s => s.Type == SessionType.Match
            && s.Date >= AsOf.AddDays(-39) && s.Date <= AsOf.AddDays(-5)).ToList();
        Assert.Equal(5, benchMatches.Count);
        Assert.All(benchMatches, m => Assert.False(matchMinutes.ContainsKey(m.Date), $"played on {m.Date}"));

        Assert.True(matchMinutes[AsOf.AddDays(-4)] >= 90);
        Assert.True(matchMinutes[AsOf] >= 90);
    }

    [Fact]
    public void Sipho_acute_load_is_well_above_chronic_by_both_methods()
    {
        var load = Data.Analyse(Get(Roster.Sipho)).Load;
        output.WriteLine($"Sipho ACWR: EWMA {load.AcwrEwma.Ratio:0.00}, uncoupled rolling {load.AcwrUncoupled.Ratio:0.00}, week change {load.WeekChange.ChangePct:0}%");

        Assert.InRange(load.AcwrEwma.Ratio!.Value, 1.5, 2.2);
        Assert.Equal(AcwrBand.RapidIncrease, load.AcwrEwma.Band);
        Assert.True(load.AcwrUncoupled.Ratio >= 1.5);
        Assert.False(load.IsLowCompliance);
        Assert.Contains(load.Flags, f => f.Kind == LoadFlagKind.RapidIncrease);
        Assert.Contains(load.Flags, f => f.Kind == LoadFlagKind.WeekChange);
    }

    [Fact]
    public void Sipho_shows_an_acute_response_after_his_first_start_in_six_weeks()
    {
        // Regression (Phase 1 review): soreness used to read 5/5 the morning after 94 unaccustomed minutes.
        var sipho = Get(Roster.Sipho);
        DateOnly firstStart = AsOf.AddDays(-4);

        var mdPlus1 = Data.Analyse(sipho, firstStart.AddDays(1)).Wellness;
        double sorenessZ = mdPlus1.Items.Single(i => i.Item == WellnessItem.Soreness).Z;
        double fatigueZ = mdPlus1.Items.Single(i => i.Item == WellnessItem.Fatigue).Z;
        output.WriteLine($"Sipho MD+1: soreness z {sorenessZ:0.0}, fatigue z {fatigueZ:0.0}");
        Assert.True(sorenessZ <= -1.5, $"soreness z {sorenessZ:0.0}");
        Assert.True(fatigueZ <= -1.0, $"fatigue z {fatigueZ:0.0}");

        // CMJ 48 h after the match is below his readiness baseline (mean of previous 6 tests) by more than the TE.
        var cmj = Data.Analyse(sipho, firstStart.AddDays(2)).Cmj;
        output.WriteLine($"Sipho CMJ 48 h: {cmj.LatestCm} cm vs baseline {cmj.BaselineCm:0.0} ({cmj.ChangePct:0.0}%), TE {cmj.TypicalErrorCm:0.00} cm");
        Assert.Equal(firstStart.AddDays(2), cmj.LatestDate);
        Assert.True(cmj.ChangePct < -2.5);
        Assert.False(cmj.IsWithinNoise);
    }

    [Fact]
    public void Sipho_is_flagged_today_wellness_caution_plus_a_cmj_dip_plus_a_load_badge()
    {
        // Demo state (brief §1.3 and §15.2, "click a red-flagged player"): wellness below usual (amber, not red) and a
        // CMJ dip 48 h after his first start (amber) = caution on 2 domains → Flag. Load adds a badge, not the status.
        var readiness = Data.Analyse(Get(Roster.Sipho)).Readiness;
        var wellness = readiness.Domains.Single(d => d.Domain == ReadinessDomain.Wellness);
        var cmj = readiness.Domains.Single(d => d.Domain == ReadinessDomain.Cmj);
        output.WriteLine($"Sipho: {readiness.Status}, index {readiness.Index?.Index}, {string.Join("; ", readiness.Reasons)}");

        // Both ambers keep ≥ 0.5 SD of margin past the amber line, so an unrelated RNG change can't silently turn the
        // demo's red-flagged player into a caution (review rule 18). Neither crosses into red (2 SD).
        Assert.Equal(DomainLevel.Amber, wellness.Level);
        Assert.InRange(wellness.Deviation!.Value, -AnalyticsDefaults.RedDeviationSd, -AnalyticsDefaults.AmberDeviationSd - 0.5);
        Assert.Equal(DomainLevel.Amber, cmj.Level);
        Assert.InRange(cmj.Deviation!.Value, -AnalyticsDefaults.RedDeviationSd, -AnalyticsDefaults.AmberDeviationSd - 0.5);
        Assert.Equal(ReadinessStatus.Flag, readiness.Status);
        Assert.Contains(readiness.LoadFlags, f => f.Kind == LoadFlagKind.RapidIncrease);
        Assert.Equal(readiness.Index!.Index, readiness.Index.Start - readiness.Index.Steps.Sum(s => s.Penalty));
    }

    [Fact]
    public void Sipho_monotony_is_up_on_his_bench_weeks()
    {
        var sipho = Get(Roster.Sipho);
        double now = Data.Analyse(sipho).Load.Monotony.Monotony!.Value;
        double bench = Enumerable.Range(1, 4).Average(w => Data.Analyse(sipho, AsOf.AddDays(-7 * w)).Load.Monotony.Monotony!.Value);
        output.WriteLine($"Sipho monotony: last 7 d {now:0.00} vs bench weeks {bench:0.00}");
        Assert.True(now > bench);
        Assert.True(now < AnalyticsDefaults.MonotonyHeuristicThreshold); // "up", not "high": copy must match the number
    }

    // ------------------------------------------------------------ 2. Liam: hamstring RTP

    [Fact]
    public void Liam_hamstring_strain_in_week_9_and_now_in_return_to_sport()
    {
        var liam = Get(Roster.Liam);
        var injury = Data.Injuries.Single(i => i.Athlete == liam);
        int week = (injury.DateOfInjury.DayNumber - Data.FirstDate.DayNumber) / 7 + 1;
        Assert.Equal(9, week);
        Assert.Contains("Hamstring", injury.Type);
        Assert.Null(injury.ReturnedOn);

        var rtp = Data.RtpCases.Single(r => r.Injury == injury);
        Assert.Equal(RtpStage.ReturnToSport, rtp.Stage);
        Assert.Null(rtp.PhysioSignOffUtc); // return to performance still needs a shared human sign-off
        Assert.Equal(AvailabilityStatus.Modified, liam.Status);

        Assert.DoesNotContain(Data.Participations, p => p.Athlete == liam
            && p.Session.Type == SessionType.Match && p.Session.Date > injury.DateOfInjury);
        Assert.Equal(4, Data.RtpCriteria.Count(c => c.RtpCase == rtp));
        Assert.All(Data.RtpCriteria.Where(c => c.RtpCase == rtp), c => Assert.Null(c.CurrentValue)); // computed on read
    }

    [Fact]
    public void Liam_meets_the_speed_criterion_but_not_the_cmj_criterion_yet()
    {
        var liam = Get(Roster.Liam);
        var injury = Data.Injuries.Single(i => i.Athlete == liam);
        double mss = Data.BaselineTests.Single(b => b.Athlete == liam && b.TestType == BaselineTestType.MaxSpeed).Value!.Value;
        double peak14 = Data.GpsSummaries.Where(g => g.Athlete == liam && g.Session.Date > AsOf.AddDays(-14)).Max(g => g.MaxSpeedMs);
        // RTP reference = mean of the last 4 pre-injury tests (never "best 2–3 of the season": biased high).
        var input = AnalyticsInputMapper.ForAthlete(liam, Data.Participations.Where(p => p.Athlete == liam), [], [],
            Data.CmjTests.Where(c => c.Athlete == liam), Data.BaselineTests.Where(b => b.Athlete == liam),
            Data.ConsentRecords.Where(c => c.Athlete == liam), AsOf, consentCheckedOn: AsOf);
        double cmjPct = CmjChange.PercentOfPreInjury(input.Cmj, injury.DateOfInjury, AsOf, AnalyticsConfig.Default)!.Value;

        output.WriteLine($"Liam: peak {peak14 / mss:P0} of MSS, CMJ {cmjPct:0}% of pre-injury");
        Assert.True(peak14 / mss >= 0.90);
        Assert.InRange(cmjPct, 85, 94.9);
    }

    [Fact]
    public void Liam_chronic_load_is_rebuilding_but_below_pre_injury()
    {
        var liam = Get(Roster.Liam);
        var injury = Data.Injuries.Single(i => i.Athlete == liam);
        double chronicNow = Data.Analyse(liam).Load.AcwrEwma.ChronicAu!.Value;
        double chronicPreInjury = Data.Analyse(liam, injury.DateOfInjury.AddDays(-1)).Load.AcwrEwma.ChronicAu!.Value;
        output.WriteLine($"Liam chronic EWMA now {chronicNow:0} vs pre-injury {chronicPreInjury:0} ({chronicNow / chronicPreInjury:P0})");
        Assert.InRange(chronicNow / chronicPreInjury, 0.60, 0.80);
    }

    // ------------------------------------------------------------ 3. Thabo: wellness + HRV dip with normal load

    [Fact]
    public void Thabo_training_load_is_in_the_typical_range()
    {
        var load = Data.Analyse(Get(Roster.Thabo)).Load;
        output.WriteLine($"Thabo ACWR EWMA {load.AcwrEwma.Ratio:0.00}");
        Assert.Equal(AcwrBand.Typical, load.AcwrEwma.Band);
        Assert.DoesNotContain(load.Flags, f => f.Kind == LoadFlagKind.RapidIncrease);
    }

    [Fact]
    public void Thabo_sleep_and_stress_are_well_below_his_normal_for_three_days()
    {
        var thabo = Get(Roster.Thabo);
        var sleepZs = new List<double>();
        var stressZs = new List<double>();

        for (int daysAgo = 0; daysAgo < 3; daysAgo++)
        {
            DateOnly day = AsOf.AddDays(-daysAgo);
            var wellness = Data.Analyse(thabo, day).Wellness;
            Assert.Equal(MetricAvailability.Available, wellness.Availability);

            double sleepZ = wellness.Items.Single(i => i.Item == WellnessItem.Sleep).Z;
            double stressZ = wellness.Items.Single(i => i.Item == WellnessItem.Stress).Z;
            output.WriteLine($"Thabo {day}: sleep z {sleepZ:0.0}, stress z {stressZ:0.0}");
            Assert.True(sleepZ <= -1.0, $"sleep z {sleepZ:0.0} on {day}");
            Assert.True(stressZ <= -1.0, $"stress z {stressZ:0.0} on {day}");
            sleepZs.Add(sleepZ);
            stressZs.Add(stressZ);
        }
        Assert.True(sleepZs.Average() <= -2.0, $"3-day sleep z {sleepZs.Average():0.0}");
        Assert.True(stressZs.Average() <= -2.0, $"3-day stress z {stressZs.Average():0.0}");
    }

    [Fact]
    public void Thabo_hrv_7_day_mean_is_below_his_normal_band()
    {
        var hrv = Data.Analyse(Get(Roster.Thabo)).Hrv;
        output.WriteLine($"Thabo roll7 {hrv.Rolling7:0.000} vs band [{hrv.BandLower:0.000}, {hrv.BandUpper:0.000}] (SWC {hrv.SwcPct:0.0}%, {hrv.DeviationSwc:0.0} SWC)");
        Assert.Equal(MetricAvailability.Available, hrv.Availability);
        Assert.Equal(HrvBandPosition.Below, hrv.Position);
        Assert.True(hrv.RestingHr7 > hrv.RestingHr60); // ↓HRV with ↑resting HR, reported as measured
    }

    [Fact]
    public void Thabo_is_flagged_on_wellness_and_hrv_with_no_load_badge()
    {
        // "GPS alone would have missed this": no load flag, but wellness and HRV are both below his own normal.
        var readiness = Data.Analyse(Get(Roster.Thabo)).Readiness;
        output.WriteLine($"Thabo: {readiness.Status}, index {readiness.Index?.Index}, {string.Join("; ", readiness.Reasons)}");
        Assert.Equal(ReadinessStatus.Flag, readiness.Status);
        Assert.Empty(readiness.LoadFlags);
        Assert.True(readiness.Domains.Single(d => d.Domain == ReadinessDomain.Wellness).Level >= DomainLevel.Amber);
        Assert.True(readiness.Domains.Single(d => d.Domain == ReadinessDomain.Hrv).Level >= DomainLevel.Amber);
    }

    // ------------------------------------------------------------ 4. Kayden: under-18 onboarding, building baseline

    [Fact]
    public void Kayden_is_17_with_guardian_consent_before_any_data()
    {
        var kayden = Get(Roster.Kayden);
        Assert.True(kayden.IsMinorOn(AsOf));
        Assert.Equal(17, kayden.AgeOn(AsOf));

        var guardian = Assert.Single(Data.Guardians, g => g.Athlete == kayden);
        Assert.EndsWith("@example.com", guardian.Email);
        var consents = Data.ConsentRecords.Where(c => c.Athlete == kayden).ToList();
        Assert.All(consents, c => Assert.Equal(ConsentGivenBy.Guardian, c.GivenBy));
        Assert.All(consents, c => Assert.Same(guardian, c.Guardian));

        DateTime firstConsent = consents.Min(c => c.TimestampUtc);
        DateOnly firstData = new[]
        {
            Data.WellnessEntries.Where(w => w.Athlete == kayden).Min(w => w.Date),
            Data.Participations.Where(p => p.Athlete == kayden).Min(p => p.Session.Date),
        }.Min();
        Assert.True(firstConsent < firstData.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
    }

    [Fact]
    public void Kayden_is_still_building_his_baselines()
    {
        var kayden = Get(Roster.Kayden);
        int historyDays = AsOf.DayNumber - kayden.JoinedOn.DayNumber + 1;
        Assert.InRange(historyDays, 10, AnalyticsDefaults.MinChronicHistoryDays - 1); // ACWR suppressed

        int wellnessBeforeToday = Data.WellnessEntries.Count(w => w.Athlete == kayden && w.Date < AsOf);
        Assert.InRange(wellnessBeforeToday, 1, AnalyticsDefaults.WellnessMinBaselineEntries - 1); // "building baseline (n/14)"

        Assert.Single(Data.CmjTests, c => c.Athlete == kayden); // CMJ baseline needs 2

        Assert.Contains(Data.BaselineTests, b => b.Athlete == kayden && b.State == BaselineTestState.Scheduled && b.Value is null);
        Assert.Contains(Data.OnboardingProgress, o => o.Athlete == kayden && o.Step == OnboardingStep.CardMint && o.State == OnboardingState.NotStarted);
        var growth = Data.GrowthMeasurements.Where(g => g.Athlete == kayden).ToList();
        Assert.True(growth.Count >= 3);
        // Academy measurements predate joining, but entered Redline only after the guardian's health consent.
        var healthConsent = Data.ConsentRecords.Single(c => c.Athlete == kayden && c.ConsentType == ConsentType.HealthMedical);
        Assert.All(growth, g => Assert.True(g.RecordedUtc > healthConsent.TimestampUtc && !string.IsNullOrEmpty(g.Source)));
        Assert.DoesNotContain(Data.Participations, p => p.Athlete == kayden && p.Session.Type == SessionType.Match);
    }

    [Fact]
    public void Kayden_reads_insufficient_data_with_designed_building_baseline_states()
    {
        var day = Data.Analyse(Get(Roster.Kayden));
        Assert.Equal(ReadinessStatus.InsufficientData, day.Readiness.Status);
        Assert.Null(day.Readiness.Index);

        Assert.Equal(MetricAvailability.BuildingBaseline, day.Load.AcwrEwma.Availability);
        Assert.Equal(15, day.Load.AcwrEwma.History.Remaining); // "Acute vs chronic load unlocks in 15 days"
        Assert.Equal(MetricAvailability.BuildingBaseline, day.Wellness.Availability);
        Assert.Equal(10, day.Wellness.Baseline.Have);
        Assert.Equal(MetricAvailability.BuildingBaseline, day.Cmj.Availability);
        Assert.Equal(1, day.Cmj.Baseline.Have); // the onboarding test; the CMJ baseline needs 2
        Assert.True(day.Hrv.IsProvisional);
    }

    // ------------------------------------------------------------ Supporting cast

    [Fact]
    public void Dylan_declined_hrv_and_wellness_so_none_was_collected()
    {
        var dylan = Get(Roster.Dylan);
        Assert.DoesNotContain(Data.WellnessEntries, w => w.Athlete == dylan);
        Assert.DoesNotContain(Data.HrvReadings, h => h.Athlete == dylan);
        Assert.DoesNotContain(Data.BaselineTests, b => b.Athlete == dylan && b.TestType is BaselineTestType.RestingHr or BaselineTestType.MorningHrv);
        Assert.Contains(Data.GpsSummaries, g => g.Athlete == dylan); // GPS consent was given

        // The engine shows "not consented", which is a different state from "not enough data", worded neutrally.
        var day = Data.Analyse(dylan);
        Assert.Equal(MetricAvailability.NotConsented, day.Wellness.Availability);
        Assert.Equal(MetricAvailability.NotConsented, day.Hrv.Availability);
        Assert.Equal(ReadinessStatus.InsufficientData, day.Readiness.Status);
        Assert.Contains("Wellness: not available", day.Readiness.Domains.Select(d => d.Reason));
        Assert.Equal(MetricAvailability.Available, day.Load.AcwrEwma.Availability);
    }

    [Fact]
    public void The_rest_of_the_squad_is_mostly_ready_with_the_odd_caution()
    {
        // Brief §3: "Everyone else gets realistic, mostly green data with natural noise and the odd amber."
        var others = Data.Athletes.Where(a => a != Get(Roster.Sipho) && a != Get(Roster.Thabo)
            && a != Get(Roster.Kayden) && a != Get(Roster.Dylan)).ToList();
        var statuses = others.Select(a => Data.Analyse(a).Readiness).ToList();
        output.WriteLine(string.Join(", ", statuses.GroupBy(r => r.Status).Select(g => $"{g.Key} {g.Count()}")));

        Assert.True(statuses.Count(r => r.Status == ReadinessStatus.Ready) >= 0.7 * others.Count);
        Assert.DoesNotContain(statuses, r => r.Status == ReadinessStatus.Flag);
        Assert.DoesNotContain(statuses, r => r.LoadFlags.Any(f => f.Kind == LoadFlagKind.RapidIncrease)); // only Sipho spikes
    }

    [Fact]
    public void Consent_withdrawal_is_a_new_record_and_history_is_kept()
    {
        var jason = Get(Roster.Jason);
        var research = Data.ConsentRecords.Where(c => c.Athlete == jason && c.ConsentType == ConsentType.Research)
            .OrderBy(c => c.TimestampUtc).ToList();
        Assert.Equal(2, research.Count);
        Assert.True(research[0].Granted);
        Assert.False(research[1].Granted);
    }

    [Fact]
    public void Mandla_is_injured_which_is_why_Sipho_was_recalled()
    {
        var mandla = Get(Roster.Mandla);
        Assert.Equal(AvailabilityStatus.Unavailable, mandla.Status);
        var injury = Data.Injuries.Single(i => i.Athlete == mandla);
        Assert.True(injury.DateOfInjury < AsOf.AddDays(-4)); // before Sipho's first start
    }

    [Fact]
    public void Mandla_runs_in_a_controlled_way_early_in_rehab()
    {
        // Phase 5 review: day 7 of a moderate calf strain, in "Rehab (control)", must not look like near-maximal running.
        // His open rehab stage runs to the planned return (day 21), so today's progress is 4/18 and peak speed
        // = MSS × (0.55 + 0.33 × 0.22) ≈ 62 % MSS.
        var mandla = Get(Roster.Mandla);
        var injury = Data.Injuries.Single(i => i.Athlete == mandla);
        double mss = Data.BaselineTests.Single(b => b.Athlete == mandla && b.TestType == BaselineTestType.MaxSpeed).Value!.Value;
        var rehab = Data.GpsSummaries.Where(g => g.Athlete == mandla && g.Session.Date > injury.DateOfInjury).ToList();
        Assert.All(rehab, g => Assert.True(g.MaxSpeedMs / mss < 0.70, $"{g.Session.Date}: {g.MaxSpeedMs / mss:P0} of MSS"));
    }

    [Fact]
    public void Closed_rtp_cases_have_a_shared_sign_off()
    {
        var closed = Data.RtpCases.Where(r => r.Stage == RtpStage.ReturnToPerformance).ToList();
        Assert.Equal(2, closed.Count);
        Assert.All(closed, r =>
        {
            Assert.NotNull(r.PhysioSignOffUtc);
            Assert.NotNull(r.PerformanceSignOffUtc);
        });
    }
}
