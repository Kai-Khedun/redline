using Redline.Analytics;
using Redline.Domain;
using Redline.Seeder.Generation;
using Redline.Seeder.Model;
using Redline.Seeder.Reporting;

namespace Redline.Seeder.Tests;

public class GeneratorTests
{
    private static SeedDataset Data => Generated.Default;

    [Fact]
    public void Same_seed_gives_identical_data()
    {
        var again = SeasonGenerator.Generate(GeneratorSettings.Default);
        Assert.Equal(Generated.Fingerprint(Data), Generated.Fingerprint(again));
    }

    [Fact]
    public void Different_seed_gives_different_data()
    {
        var other = SeasonGenerator.Generate(GeneratorSettings.Default with { Seed = 7 });
        Assert.NotEqual(Generated.Fingerprint(Data), Generated.Fingerprint(other));
    }

    [Fact]
    public void Default_block_is_20_weeks_ending_on_the_as_of_wednesday()
    {
        Assert.Equal(new DateOnly(2026, 12, 9), Data.AsOfDate);
        Assert.Equal(DayOfWeek.Wednesday, Data.AsOfDate.DayOfWeek);
        Assert.Equal(140, Data.AsOfDate.DayNumber - Data.FirstDate.DayNumber + 1);
        Assert.Equal(Data.AsOfDate, Data.Sessions.Max(s => s.Date));
    }

    [Theory]
    [InlineData("2026-12-10")] // Thursday
    public void As_of_must_be_a_wednesday(string asOf)
    {
        var settings = GeneratorSettings.Default with { AsOf = DateOnly.Parse(asOf) };
        Assert.Throws<ArgumentException>(() => SeasonGenerator.Generate(settings));
    }

    [Fact]
    public void Squad_is_25_fictional_players_in_a_4_3_3_shape()
    {
        Assert.Equal(25, Data.Athletes.Count);
        Assert.All(Data.Athletes, a => Assert.True(a.IsSynthetic));
        Assert.Equal(Data.Athletes.Count, Data.Athletes.Select(a => a.ShirtNumber).Distinct().Count());
        var counts = Data.Athletes.GroupBy(a => a.Position).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(3, counts[Position.GK]);
        Assert.Equal(4, counts[Position.CB]);
        Assert.Equal(4, counts[Position.FB]);
        Assert.Equal(6, counts[Position.CM]);
        Assert.Equal(4, counts[Position.W]);
        Assert.Equal(4, counts[Position.FW]);
    }

    [Fact]
    public void Season_has_saturday_matches_plus_three_midweek_fixtures()
    {
        var matches = Data.Sessions.Where(s => s.Type == SessionType.Match).ToList();
        Assert.Equal(3, matches.Count(m => m.Date.DayOfWeek == DayOfWeek.Wednesday));
        Assert.All(matches, m => Assert.Contains(m.Date.DayOfWeek, new[] { DayOfWeek.Saturday, DayOfWeek.Wednesday }));
        Assert.All(matches, m => Assert.False(string.IsNullOrWhiteSpace(m.Opponent)));
    }

    [Fact]
    public void Every_match_fields_eleven_starters_and_a_goalkeeper_plays_the_whole_game()
    {
        foreach (var match in Data.Sessions.Where(s => s.Type == SessionType.Match))
        {
            var played = Data.Participations.Where(p => p.Session == match).ToList();
            Assert.InRange(played.Count, 14, 16); // 11 starters + 3–5 substitutes
            Assert.Single(played, p => p.Athlete.Position == Position.GK);
        }
    }

    [Fact]
    public void Generated_data_passes_physiological_range_unit_and_consent_checks()
    {
        var problems = PhysiologicalRanges.Validate(Data);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Per_position_match_averages_are_within_the_research_priors()
    {
        // Hard gate at ±2 SD (unit bugs, broken generator); the sanity report warns beyond ±1 SD.
        var checks = SanityReport.PositionChecks(Data);
        var failures = checks.SelectMany(p => p.Metrics.Where(m => !m.Passed)
            .Select(m => $"{p.Position} {m.Name}: {m.Observed:0.0} beyond {m.Prior.Mean} ± 2 × {m.Prior.Sd}"));
        Assert.Empty(failures);
        Assert.All(checks, c => Assert.True(c.Appearances >= 10, $"{c.Position}: only {c.Appearances} appearances"));
    }

    [Fact]
    public void Sanity_report_passes()
    {
        var report = SanityReport.Build(Data);
        Assert.True(report.Passed, report.Text);
        Assert.Contains("RESULT: PASS", report.Text);
    }

    [Fact]
    public void Speed_thresholds_are_stored_in_metres_per_second()
    {
        // The classic bug: 19.8 km/h = 5.5 m/s and 25.2 km/h = 7.0 m/s.
        Assert.All(Data.GpsSummaries, g =>
        {
            Assert.Equal(5.5, g.HsrThresholdMs, 9);
            Assert.Equal(7.0, g.SprintThresholdMs, 9);
            Assert.Equal(10, g.SampleRateHz);
            Assert.Equal(0.5, g.MinEffortDurationS);
            Assert.Equal(1.0, g.SprintMinEffortDurationS);
            Assert.Equal(3.0, g.AccelThresholdMs2);
            Assert.Equal(-3.0, g.DecelThresholdMs2);
            Assert.Equal(0.5, g.AccelMinDurationS);
        });
    }

    [Fact]
    public void Every_athlete_starts_at_fitness_fatigue_steady_state_on_their_first_day()
    {
        // Regression (Phase 1 review): Kayden's model used to "detrain" for 127 days before he joined.
        Assert.Equal(Data.Athletes.Count, Data.FatigueBalanceOnJoinMorning.Count);
        Assert.All(Data.FatigueBalanceOnJoinMorning, kv => Assert.True(Math.Abs(kv.Value) < 0.01, $"{kv.Key}: {kv.Value:0.000}"));
    }

    [Fact]
    public void Training_intensity_by_match_day_is_plausible()
    {
        // Coutinho et al. 2024: MD-2 ≈ 49–65 m/min, MD-3 ≈ 104 m/min (1st division). Recovery should be the lowest.
        var minutes = Data.Participations.ToDictionary(p => (p.Session, p.Athlete), p => p.DurationMin);
        double MetresPerMinute(MatchDayCode code, SessionType type) => Data.GpsSummaries
            .Where(g => g.Session.MatchDayCode == code && g.Session.Type == type && g.Athlete.Position != Position.GK)
            .Average(g => g.TotalDistanceM / minutes[(g.Session, g.Athlete)]);

        Assert.InRange(MetresPerMinute(MatchDayCode.MDMinus2, SessionType.Training), 49, 70);
        Assert.InRange(MetresPerMinute(MatchDayCode.MDMinus3, SessionType.Training), 85, 110);
        Assert.True(MetresPerMinute(MatchDayCode.MDPlus1, SessionType.Recovery) < MetresPerMinute(MatchDayCode.MDMinus1, SessionType.Training));
    }

    [Fact]
    public void Rest_days_have_no_sessions_and_count_as_zero_load()
    {
        var athlete = Data.AthletesByKey[Roster.Thabo];
        var loads = Data.DailyLoads(athlete);
        Assert.Equal(140, loads.Count);
        Assert.Contains(loads, kv => kv.Value == 0); // MD+2 days off are present as 0, not missing
    }

    [Fact]
    public void Some_rpe_ratings_are_missing_and_stay_null_not_zero()
    {
        var missing = Data.Participations.Where(p => p.Rpe is null).ToList();
        Assert.NotEmpty(missing);
        Assert.All(missing, p => Assert.Null(p.SrpeLoad));
        Assert.InRange(missing.Count / (double)Data.Participations.Count, 0.01, 0.06);
    }

    [Fact]
    public void Wellness_compliance_is_realistic_and_two_players_always_answer_three()
    {
        foreach (var key in new[] { Roster.Pieter, Roster.Ricardo })
        {
            var entries = Data.WellnessEntries.Where(w => w.Athlete == Data.AthletesByKey[key]).ToList();
            double allThrees = entries.Count(w => w is { Fatigue: 3, Sleep: 3, Soreness: 3, Stress: 3, Mood: 3 }) / (double)entries.Count;
            Assert.True(allThrees > 0.85, $"{key}: {allThrees:P0}");
        }
        int consenting = Data.Athletes.Count(a => Data.WellnessEntries.Any(w => w.Athlete == a));
        Assert.Equal(24, consenting); // Dylan declined HRV & wellness
    }

    [Fact]
    public void Thresholds_are_seeded_from_analytics_defaults()
    {
        Assert.Equal(AnalyticsDefaults.All.Count, Data.ThresholdConfigs.Count);
        Assert.Equal(5.5, Data.ThresholdConfigs.Single(t => t.Key == "Gps.HsrThresholdMs").Value);
    }

    [Fact]
    public void Planner_starts_from_a_seven_day_plan_with_saturdays_match()
    {
        var plan = Data.PlannedSessions.OrderBy(p => p.Date).ToList();
        Assert.Equal(7, plan.Count);
        Assert.Equal(Data.AsOfDate.AddDays(1), plan[0].Date);
        Assert.Equal("md+1-recovery", plan[0].TemplateKey);
        Assert.Equal("match", plan.Single(p => p.Date.DayOfWeek == DayOfWeek.Saturday).TemplateKey);
        Assert.Contains(plan, p => p.TemplateKey == "md-3-high-intensity");
        Assert.All(plan, p => Assert.Null(p.Athlete));
    }
}
