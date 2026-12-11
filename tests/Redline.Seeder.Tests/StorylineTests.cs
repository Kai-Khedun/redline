using Redline.Analytics;
using Redline.Domain;
using Redline.Seeder.Generation;
using Redline.Seeder.Model;
using Xunit.Abstractions;

namespace Redline.Seeder.Tests;

/// <summary>The four demo storylines (brief §3) must be visible in the generated data.</summary>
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
        var loads = StorylineMath.DailyLoads(Data, Get(Roster.Sipho));
        double ewma = StorylineMath.AcwrEwma(loads);
        double uncoupled = StorylineMath.AcwrUncoupled(loads);
        output.WriteLine($"Sipho ACWR: EWMA {ewma:0.00}, uncoupled rolling {uncoupled:0.00}");

        Assert.InRange(ewma, 1.5, 2.2);
        Assert.True(uncoupled >= 1.5, $"uncoupled {uncoupled:0.00}");
    }

    [Fact]
    public void Sipho_shows_an_acute_response_after_his_first_start_in_six_weeks()
    {
        // Regression (Phase 1 review): soreness used to read 5/5 the morning after 94 unaccustomed minutes.
        var sipho = Get(Roster.Sipho);
        DateOnly firstStart = AsOf.AddDays(-4);
        var wellness = Data.WellnessEntries.Where(w => w.Athlete == sipho).ToDictionary(w => w.Date);
        var before = wellness.Values.Where(w => w.Date < firstStart && w.Date >= firstStart.AddDays(-28)).ToList();

        double sorenessZ = StorylineMath.Z(wellness[firstStart.AddDays(1)].Soreness, [.. before.Select(w => (double)w.Soreness)], AnalyticsDefaults.WellnessSdFloor);
        double fatigueZ = StorylineMath.Z(wellness[firstStart.AddDays(1)].Fatigue, [.. before.Select(w => (double)w.Fatigue)], AnalyticsDefaults.WellnessSdFloor);
        output.WriteLine($"Sipho MD+1: soreness z {sorenessZ:0.0}, fatigue z {fatigueZ:0.0}");
        Assert.True(sorenessZ <= -1.5, $"soreness z {sorenessZ:0.0}");
        Assert.True(fatigueZ <= -1.0, $"fatigue z {fatigueZ:0.0}");

        // CMJ 48 h after the match is below his readiness baseline (mean of previous 6 tests) by more than ~TE (2.5%).
        var cmj = Data.CmjTests.Where(c => c.Athlete == sipho).OrderBy(c => c.Date).ToList();
        var at48h = cmj.Single(c => c.Date == firstStart.AddDays(2));
        double baseline = cmj.Where(c => c.Date < at48h.Date).TakeLast(AnalyticsDefaults.CmjBaselineWindowTests).Average(c => c.JumpHeightCm);
        output.WriteLine($"Sipho CMJ 48 h: {at48h.JumpHeightCm} cm vs baseline {baseline:0.0} ({at48h.JumpHeightCm / baseline - 1:P1})");
        Assert.True(at48h.JumpHeightCm / baseline < 0.975);
    }

    [Fact]
    public void Sipho_reads_caution_not_red_on_the_as_of_morning()
    {
        // Intended demo state: Caution (wellness beyond −1 SD) + a load badge. Not red: red is "beyond 2 SD".
        var sipho = Get(Roster.Sipho);
        var entries = Data.WellnessEntries.Where(w => w.Athlete == sipho).ToList();
        var today = entries.Single(w => w.Date == AsOf);
        var baseline = entries.Where(w => w.Date < AsOf && w.Date >= AsOf.AddDays(-AnalyticsDefaults.WellnessBaselineDays)).ToList();
        Func<WellnessEntry, int>[] items = [w => w.Fatigue, w => w.Sleep, w => w.Soreness, w => w.Stress, w => w.Mood];
        double wellnessZ = items.Average(item =>
            StorylineMath.Z(item(today), [.. baseline.Select(w => (double)item(w))], AnalyticsDefaults.WellnessSdFloor));
        output.WriteLine($"Sipho as-of wellness z {wellnessZ:0.00}");
        Assert.InRange(wellnessZ, -AnalyticsDefaults.RedDeviationSd, -AnalyticsDefaults.AmberDeviationSd);
    }

    [Fact]
    public void Sipho_monotony_is_up_on_his_bench_weeks()
    {
        var loads = StorylineMath.DailyLoads(Data, Get(Roster.Sipho));
        static double Monotony(IEnumerable<int> week)
        {
            var values = week.Select(v => (double)v).ToList();
            double mean = values.Average();
            double sd = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
            return mean / sd;
        }
        double now = Monotony(loads.TakeLast(7));
        double bench = Enumerable.Range(1, 4).Average(w => Monotony(loads.SkipLast(7 * w).TakeLast(7)));
        output.WriteLine($"Sipho monotony: last 7 d {now:0.00} vs bench weeks {bench:0.00}");
        Assert.True(now > bench);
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
        double cmjBaseline = Data.CmjTests.Where(c => c.Athlete == liam && c.Date < injury.DateOfInjury)
            .OrderBy(c => c.Date).TakeLast(AnalyticsDefaults.CmjRtpReferenceTests).Average(c => c.JumpHeightCm);
        double latestCmj = Data.CmjTests.Where(c => c.Athlete == liam).OrderBy(c => c.Date).Last().JumpHeightCm;

        output.WriteLine($"Liam: peak {peak14 / mss:P0} of MSS, CMJ {latestCmj / cmjBaseline:P0} of baseline");
        Assert.True(peak14 / mss >= 0.90);
        Assert.InRange(latestCmj / cmjBaseline, 0.85, 0.949);
    }

    [Fact]
    public void Liam_chronic_load_is_rebuilding_but_below_pre_injury()
    {
        var liam = Get(Roster.Liam);
        var injury = Data.Injuries.Single(i => i.Athlete == liam);
        var loads = Data.DailyLoads(liam);
        var beforeInjury = loads.Where(kv => kv.Key < injury.DateOfInjury).Select(kv => kv.Value).ToList();
        double chronicNow = StorylineMath.Ewma([.. loads.Values], 28);
        double chronicPreInjury = StorylineMath.Ewma(beforeInjury, 28);
        output.WriteLine($"Liam chronic EWMA now {chronicNow:0} vs pre-injury {chronicPreInjury:0} ({chronicNow / chronicPreInjury:P0})");
        Assert.InRange(chronicNow / chronicPreInjury, 0.60, 0.80);
    }

    // ------------------------------------------------------------ 3. Thabo: wellness + HRV dip with normal load

    [Fact]
    public void Thabo_training_load_is_in_the_typical_range()
    {
        var loads = StorylineMath.DailyLoads(Data, Get(Roster.Thabo));
        double ewma = StorylineMath.AcwrEwma(loads);
        output.WriteLine($"Thabo ACWR EWMA {ewma:0.00}");
        Assert.InRange(ewma, AnalyticsDefaults.AcwrTypicalRangeLow, AnalyticsDefaults.AcwrTypicalRangeHigh);
    }

    [Fact]
    public void Thabo_sleep_and_stress_are_well_below_his_normal_for_three_days()
    {
        var thabo = Get(Roster.Thabo);
        var entries = Data.WellnessEntries.Where(w => w.Athlete == thabo).ToDictionary(w => w.Date);
        var sleepZs = new List<double>();
        var stressZs = new List<double>();

        for (int daysAgo = 0; daysAgo < 3; daysAgo++)
        {
            DateOnly day = AsOf.AddDays(-daysAgo);
            var baseline = entries.Values.Where(w => w.Date < day && w.Date >= day.AddDays(-AnalyticsDefaults.WellnessBaselineDays)).ToList();
            Assert.True(baseline.Count >= AnalyticsDefaults.WellnessMinBaselineEntries);

            double sleepZ = StorylineMath.Z(entries[day].Sleep, [.. baseline.Select(w => (double)w.Sleep)], AnalyticsDefaults.WellnessSdFloor);
            double stressZ = StorylineMath.Z(entries[day].Stress, [.. baseline.Select(w => (double)w.Stress)], AnalyticsDefaults.WellnessSdFloor);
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
        var thabo = Get(Roster.Thabo);
        var hrv = Data.HrvReadings.Where(h => h.Athlete == thabo).ToList();
        var last7 = hrv.Where(h => h.Date > AsOf.AddDays(-7)).Select(h => h.LnRmssd).ToList();
        var last60 = hrv.Where(h => h.Date > AsOf.AddDays(-60)).Select(h => h.LnRmssd).ToList();
        Assert.True(last7.Count >= AnalyticsDefaults.HrvMinValuesInRollingWindow);

        // AIS method: band = base60 × (1 ± SWC%/100), SWC% = 0.5 × CV60.
        double base60 = last60.Average();
        double sd60 = Math.Sqrt(last60.Sum(v => (v - base60) * (v - base60)) / (last60.Count - 1));
        double swcPct = AnalyticsDefaults.HrvSwcFractionOfCv * (sd60 / base60 * 100);
        double lower = base60 * (1 - swcPct / 100);
        output.WriteLine($"Thabo roll7 {last7.Average():0.000} vs band lower {lower:0.000} (base60 {base60:0.000}, SWC {swcPct:0.0}%)");
        Assert.True(last7.Average() < lower);

        var restingHrLast3 = hrv.Where(h => h.Date > AsOf.AddDays(-3)).Average(h => h.RestingHr!.Value);
        var restingHrBefore = hrv.Where(h => h.Date <= AsOf.AddDays(-7)).Average(h => h.RestingHr!.Value);
        Assert.True(restingHrLast3 > restingHrBefore);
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

    // ------------------------------------------------------------ Supporting cast

    [Fact]
    public void Dylan_declined_hrv_and_wellness_so_none_was_collected()
    {
        var dylan = Get(Roster.Dylan);
        Assert.DoesNotContain(Data.WellnessEntries, w => w.Athlete == dylan);
        Assert.DoesNotContain(Data.HrvReadings, h => h.Athlete == dylan);
        Assert.DoesNotContain(Data.BaselineTests, b => b.Athlete == dylan && b.TestType is BaselineTestType.RestingHr or BaselineTestType.MorningHrv);
        Assert.Contains(Data.GpsSummaries, g => g.Athlete == dylan); // GPS consent was given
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
