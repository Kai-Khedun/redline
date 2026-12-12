using System.Text;
using Redline.Analytics;
using Redline.Analytics.Readiness;
using Redline.Domain;
using Redline.Seeder.Generation;
using Redline.Seeder.Model;

namespace Redline.Seeder.Reporting;

/// <summary>One row of the per-position match table.</summary>
internal sealed record PositionCheck(Position Position, int Appearances, IReadOnlyList<MetricCheck> Metrics)
{
    public bool Passed => Metrics.All(m => m.Passed);
}

/// <summary>
/// Observed per-90 average vs the literature prior. Fails beyond ±2 SD (a unit bug or broken generator);
/// warns beyond ±1 SD. A ±1 SD hard gate would flip on unrelated RNG changes, because a position with one
/// regular starter (the striker) averages a single player (Phase 1 review).
/// </summary>
internal sealed record MetricCheck(string Name, double Observed, Prior Prior)
{
    public bool WithinOneSd => Prior.Contains(Observed);
    public bool Passed => Math.Abs(Observed - Prior.Mean) <= 2 * Prior.Sd;
}

/// <summary>
/// The Phase 1 sanity report: per-position match averages vs the research priors, hard range checks,
/// and raw storyline facts (plain sums and means: the real metrics arrive with Redline.Analytics in Phase 2).
/// </summary>
internal sealed class SanityReport
{
    /// <summary>Only near-full appearances are compared with per-90 priors.</summary>
    public const int MinMinutesForPositionCheck = 75;

    private SanityReport(string text, bool passed, IReadOnlyList<PositionCheck> positions, IReadOnlyList<string> problems)
    {
        Text = text;
        Passed = passed;
        Positions = positions;
        RangeProblems = problems;
    }

    public string Text { get; }
    public bool Passed { get; }
    public IReadOnlyList<PositionCheck> Positions { get; }
    public IReadOnlyList<string> RangeProblems { get; }

    public static IReadOnlyList<PositionCheck> PositionChecks(SeedDataset data)
    {
        var minutes = data.Participations.ToDictionary(p => (p.Session, p.Athlete), p => p.DurationMin);
        var matchRows = data.GpsSummaries
            .Where(g => g.Session.Type == SessionType.Match && g.DataQuality == DataQuality.Good)
            .Select(g => (Gps: g, Minutes: minutes[(g.Session, g.Athlete)]))
            .Where(x => x.Minutes >= MinMinutesForPositionCheck)
            .ToList();

        var checks = new List<PositionCheck>();
        foreach (var (position, prior) in PositionalPriors.ByPosition)
        {
            var rows = matchRows.Where(x => x.Gps.Athlete.Position == position).ToList();
            if (rows.Count == 0)
            {
                checks.Add(new PositionCheck(position, 0, [new MetricCheck("appearances", 0, new Prior(1, 0))]));
                continue;
            }
            double Per90(Func<GpsSummary, double> value) => rows.Average(x => value(x.Gps) * 90.0 / x.Minutes);
            checks.Add(new PositionCheck(position, rows.Count,
            [
                new MetricCheck("TD (m)", Per90(g => g.TotalDistanceM), prior.TotalDistanceM),
                new MetricCheck("HSR 19.8–25.2 (m)", Per90(g => g.HsrDistanceM), prior.HsrDistanceM),
                new MetricCheck("Sprint >25.2 (m)", Per90(g => g.SprintDistanceM), prior.SprintDistanceM),
                new MetricCheck("Peak (km/h)", rows.Average(x => x.Gps.MaxSpeedMs * AnalyticsDefaults.KmhPerMs), prior.PeakSpeedKmh),
                new MetricCheck("Accels >3", Per90(g => g.Accels), prior.Accels),
                new MetricCheck("Decels <−3", Per90(g => g.Decels), prior.Decels),
            ]));
        }
        return checks;
    }

    public static SanityReport Build(SeedDataset data)
    {
        var sb = new StringBuilder();
        var positions = PositionChecks(data);
        var problems = PhysiologicalRanges.Validate(data);
        bool passed = positions.All(p => p.Passed) && problems.Count == 0;

        sb.AppendLine("REDLINE SEEDER: sanity report");
        sb.AppendLine($"Seed {data.Settings.Seed} · {data.Settings.Weeks} weeks · {data.FirstDate:yyyy-MM-dd} → {data.AsOfDate:yyyy-MM-dd} (as-of, {data.AsOfDate.DayOfWeek}) · generator v{SeasonGenerator.Version}");
        sb.AppendLine("All athletes are fictional and all season data is synthetic.");
        sb.AppendLine();

        // ---- Counts
        var byPosition = data.Athletes.GroupBy(a => a.Position).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}");
        sb.AppendLine($"Squad: {data.Athletes.Count} athletes ({string.Join(", ", byPosition)}); under 18: {data.Athletes.Count(a => a.IsMinorOn(data.AsOfDate))}");
        int matches = data.Sessions.Count(s => s.Type == SessionType.Match);
        sb.AppendLine($"Sessions {data.Sessions.Count} (matches {matches}) · participations {data.Participations.Count} · GPS {data.GpsSummaries.Count} · wellness {data.WellnessEntries.Count} · HRV {data.HrvReadings.Count} · CMJ {data.CmjTests.Count} · injuries {data.Injuries.Count} · consent records {data.ConsentRecords.Count}");
        sb.AppendLine($"Wellness check-in compliance (consenting athletes, days since joining): {WellnessCompliance(data):P1} · missing RPE: {data.Participations.Count(p => p.Rpe is null) / (double)data.Participations.Count:P1} · GPS quality fair/poor: {data.GpsSummaries.Count(g => g.DataQuality == DataQuality.Fair)}/{data.GpsSummaries.Count(g => g.DataQuality == DataQuality.Poor)}");
        sb.AppendLine();

        // ---- Per-position match demands
        sb.AppendLine($"Per-position match averages, per 90 min (appearances ≥ {MinMinutesForPositionCheck} min, good-quality GPS)");
        sb.AppendLine("vs research priors mean ± SD (Baptista 2019, Mallo 2015, Gualtieri 2023; GK + accel rows estimated). ✓ within ±1 SD · ⚠ within ±2 SD · ✗ outside (fails)");
        string[] headers = ["TD (m)", "HSR 19.8–25.2 (m)", "Sprint >25.2 (m)", "Peak (km/h)", "Accels >3", "Decels <−3"];
        sb.AppendLine($"{"Pos",-4}{"n",5}  " + string.Join("  ", headers.Select(h => $"{h,-22}")));
        foreach (var row in positions)
        {
            var cells = row.Metrics.Select(m => $"{Format(m.Observed)} {(m.WithinOneSd ? "✓" : m.Passed ? "⚠" : "✗")} [{Format(m.Prior.Mean)}±{Format(m.Prior.Sd)}]");
            sb.AppendLine($"{row.Position,-4}{row.Appearances,5}  " + string.Join("  ", cells.Select(c => $"{c,-22}")));
        }
        sb.AppendLine();

        // ---- Training intensity (assumption check)
        sb.AppendLine("Training sessions by template (ASSUMPTION: shares of match demand from brief §7.3, unsourced)");
        var minutes = data.Participations.ToDictionary(p => (p.Session, p.Athlete), p => p);
        foreach (var title in SessionTemplates.All.Where(t => t.Type != SessionType.Match).Select(t => t.Title))
        {
            var rows = data.GpsSummaries.Where(g => g.Session.Title == title && g.Athlete.Position != Position.GK).ToList();
            if (rows.Count == 0)
            {
                continue;
            }
            double mPerMin = rows.Average(g => g.TotalDistanceM / minutes[(g.Session, g.Athlete)].DurationMin);
            double srpe = rows.Select(g => minutes[(g.Session, g.Athlete)].SrpeLoad).Where(l => l is not null).Average(l => l!.Value);
            sb.AppendLine($"  {title,-30} n={rows.Count,4}  TD {rows.Average(g => g.TotalDistanceM),6:0} m  {mPerMin,4:0} m/min  HSR {rows.Average(g => g.HsrDistanceM),4:0} m  sRPE {srpe,4:0} AU");
        }
        sb.AppendLine();

        // ---- Hard range checks
        sb.AppendLine(problems.Count == 0
            ? "Physiological range, unit-consistency and consent-gating checks: all passed."
            : $"Physiological range / consent checks: {problems.Count} problem(s)");
        foreach (var problem in problems)
        {
            sb.AppendLine($"  ✗ {problem}");
        }
        sb.AppendLine();

        // ---- Storylines
        sb.AppendLine("Storyline facts (raw sums and means)");
        AppendStorylines(sb, data);
        sb.AppendLine();

        AppendEngineReadiness(sb, data);
        sb.AppendLine();

        sb.AppendLine(passed ? "RESULT: PASS" : "RESULT: FAIL");
        return new SanityReport(sb.ToString(), passed, positions, problems);
    }

    private static string Format(double value) => Math.Abs(value) >= 100 ? $"{value:0}" : $"{value:0.0}";

    private static double WellnessCompliance(SeedDataset data)
    {
        int possible = 0;
        foreach (var athlete in data.Athletes)
        {
            bool consents = data.WellnessEntries.Any(w => w.Athlete == athlete);
            if (!consents)
            {
                continue;
            }
            DateOnly start = athlete.JoinedOn > data.FirstDate ? athlete.JoinedOn : data.FirstDate;
            possible += data.AsOfDate.DayNumber - start.DayNumber + 1;
        }
        return possible == 0 ? 0 : data.WellnessEntries.Count / (double)possible;
    }

    private static void AppendStorylines(StringBuilder sb, SeedDataset data)
    {
        DateOnly asOf = data.AsOfDate;
        int WindowLoad(Athlete a, int fromDaysAgo, int toDaysAgo) =>
            data.DailyLoads(a).Where(kv => kv.Key >= asOf.AddDays(-fromDaysAgo) && kv.Key <= asOf.AddDays(-toDaysAgo)).Sum(kv => kv.Value);

        // 1. Sipho
        var sipho = data.AthletesByKey[Roster.Sipho];
        var weeklyMinutes = Enumerable.Range(0, 6).Reverse().Select(w =>
            data.Participations.Where(p => p.Athlete == sipho && p.Session.Type == SessionType.Match
                && p.Session.Date > asOf.AddDays(-7 * (w + 1)) && p.Session.Date <= asOf.AddDays(-7 * w)).Sum(p => p.DurationMin));
        int siphoLast7 = WindowLoad(sipho, 6, 0);
        double siphoWeeks2To4 = WindowLoad(sipho, 27, 7) / 3.0;
        sb.AppendLine($"  1. Sipho Ndlovu (CM): match minutes per week, oldest → newest: {string.Join(" · ", weeklyMinutes)}");
        sb.AppendLine($"     sRPE last 7 d {siphoLast7} AU vs weeks 2–4 mean {siphoWeeks2To4:0} AU/week (×{siphoLast7 / siphoWeeks2To4:0.00})");

        // 2. Liam
        var liam = data.AthletesByKey[Roster.Liam];
        var liamInjury = data.Injuries.Single(i => i.Athlete == liam);
        var liamRtp = data.RtpCases.Single(r => r.Injury == liamInjury);
        double mss = data.BaselineTests.Single(b => b.Athlete == liam && b.TestType == BaselineTestType.MaxSpeed).Value!.Value;
        double peak14 = data.GpsSummaries.Where(g => g.Athlete == liam && g.Session.Date > asOf.AddDays(-14)).Max(g => g.MaxSpeedMs);
        var preInjuryCmj = data.CmjTests.Where(c => c.Athlete == liam && c.Date < liamInjury.DateOfInjury)
            .OrderBy(c => c.Date).TakeLast(AnalyticsDefaults.CmjRtpReferenceTests).Average(c => c.JumpHeightCm);
        var latestCmj = data.CmjTests.Where(c => c.Athlete == liam).OrderBy(c => c.Date).Last();
        int daysSinceInjury = asOf.DayNumber - liamInjury.DateOfInjury.DayNumber;
        int injuryAgo = daysSinceInjury;
        double recent28 = WindowLoad(liam, 27, 0) / 4.0;
        double preInjury28 = WindowLoad(liam, injuryAgo + 28, injuryAgo + 1) / 4.0;
        sb.AppendLine($"  2. Liam Petersen (RB): injured {liamInjury.DateOfInjury:yyyy-MM-dd} ({daysSinceInjury} d ago), RTP stage {liamRtp.Stage} since {liamRtp.StageEnteredOn:yyyy-MM-dd}, status {liam.Status}");
        sb.AppendLine($"     peak speed last 14 d {peak14 * AnalyticsDefaults.KmhPerMs:0.0} km/h = {peak14 / mss:P0} of baseline MSS · latest CMJ {latestCmj.JumpHeightCm} cm = {latestCmj.JumpHeightCm / preInjuryCmj:P0} of last-{AnalyticsDefaults.CmjRtpReferenceTests} pre-injury mean · 4-week load {recent28:0} vs pre-injury {preInjury28:0} AU/week ({recent28 / preInjury28:P0})");

        // 3. Thabo
        var thabo = data.AthletesByKey[Roster.Thabo];
        var thaboWellness = data.WellnessEntries.Where(w => w.Athlete == thabo).ToList();
        var last3 = thaboWellness.Where(w => w.Date > asOf.AddDays(-3)).ToList();
        var before = thaboWellness.Where(w => w.Date <= asOf.AddDays(-3) && w.Date > asOf.AddDays(-31)).ToList();
        var thaboHrv = data.HrvReadings.Where(h => h.Athlete == thabo).ToList();
        double ln7 = thaboHrv.Where(h => h.Date > asOf.AddDays(-7)).Average(h => h.LnRmssd);
        var ln60 = thaboHrv.Where(h => h.Date > asOf.AddDays(-60)).Select(h => h.LnRmssd).ToList();
        int thaboLast7 = WindowLoad(thabo, 6, 0);
        double thaboWeeks2To4 = WindowLoad(thabo, 27, 7) / 3.0;
        sb.AppendLine($"  3. Thabo Mkhize (ST): last 3 d sleep {last3.Average(w => w.Sleep):0.0} / stress {last3.Average(w => w.Stress):0.0} vs previous 28 d {before.Average(w => w.Sleep):0.0} / {before.Average(w => w.Stress):0.0} (1–5, higher = better)");
        sb.AppendLine($"     lnRMSSD 7-d mean {ln7:0.00} vs 60-d mean {ln60.Average():0.00} (SD {StdDev(ln60):0.00}) · sRPE last 7 d {thaboLast7} vs weeks 2–4 mean {thaboWeeks2To4:0} AU/week (×{thaboLast7 / thaboWeeks2To4:0.00})");

        // 4. Kayden
        var kayden = data.AthletesByKey[Roster.Kayden];
        int historyDays = asOf.DayNumber - kayden.JoinedOn.DayNumber + 1;
        var guardianConsent = data.ConsentRecords.Where(c => c.Athlete == kayden).Min(c => c.TimestampUtc);
        int wellnessBeforeToday = data.WellnessEntries.Count(w => w.Athlete == kayden && w.Date < asOf);
        sb.AppendLine($"  4. Kayden Moodley (LW): age {kayden.AgeOn(asOf)}, joined {kayden.JoinedOn:yyyy-MM-dd} ({historyDays} days of history; chronic load needs {AnalyticsDefaults.MinChronicHistoryDays}) · guardian consent {guardianConsent:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine($"     wellness entries before today {wellnessBeforeToday}/{AnalyticsDefaults.WellnessMinBaselineEntries} needed · CMJ tests {data.CmjTests.Count(c => c.Athlete == kayden)}/{AnalyticsDefaults.CmjMinBaselineSessions} needed · growth measurements {data.GrowthMeasurements.Count(g => g.Athlete == kayden)}");

        var mandla = data.AthletesByKey[Roster.Mandla];
        var mandlaInjury = data.Injuries.Single(i => i.Athlete == mandla);
        sb.AppendLine($"  +  Mandla Mahlangu (CM): {mandlaInjury.Type} on {mandlaInjury.DateOfInjury:yyyy-MM-dd} → why Sipho was recalled; status {mandla.Status}");
    }

    /// <summary>What the real engine (Redline.Analytics) says on the as-of date.</summary>
    private static void AppendEngineReadiness(StringBuilder sb, SeedDataset data)
    {
        var results = data.Athletes.Select(a => (Athlete: a, Day: data.Analyse(a))).ToList();
        var counts = Enum.GetValues<ReadinessStatus>()
            .Select(s => $"{s} {results.Count(r => r.Day.Readiness.Status == s)}");
        sb.AppendLine($"Readiness on {data.AsOfDate:yyyy-MM-dd} (Redline.Analytics engine): {string.Join(" · ", counts)}");
        foreach (var key in new[] { Roster.Sipho, Roster.Liam, Roster.Thabo, Roster.Kayden })
        {
            var (athlete, day) = results.Single(r => r.Athlete == data.AthletesByKey[key]);
            string acwr = day.Load.AcwrEwma.Ratio is double ratio
                ? $"ACWR {ratio:0.00} (EWMA) / {day.Load.AcwrUncoupled.Ratio:0.00} (uncoupled)"
                : $"ACWR unlocks in {day.Load.AcwrEwma.History.Remaining} days";
            string index = day.Readiness.Index is { } i ? $"index {i.Index:0.0}" : "no index";
            string reasons = day.Readiness.Reasons.Count == 0 ? "no flags" : string.Join("; ", day.Readiness.Reasons);
            sb.AppendLine($"  {athlete.FullName,-16} {day.Readiness.Status,-16} {index,-11} {acwr} · {reasons}");
        }

        // Alert rate over weeks, not just on demo day (Robertson, Bartlett & Gastin 2017): too many flags = alarm fatigue.
        string[] storyline = [Roster.Sipho, Roster.Liam, Roster.Thabo, Roster.Kayden, Roster.Dylan];
        var others = data.Athletes.Where(a => !storyline.Any(k => data.AthletesByKey[k] == a)).ToList();
        var statuses = Enumerable.Range(0, 56)
            .SelectMany(d => others.Select(a => data.Analyse(a, data.AsOfDate.AddDays(-d)).Readiness.Status))
            .ToList();
        string rate = string.Join(" · ", Enum.GetValues<ReadinessStatus>()
            .Select(s => $"{s} {statuses.Count(x => x == s) * 100.0 / statuses.Count:0}%"));
        sb.AppendLine($"Alert rate, last 8 weeks, {others.Count} non-storyline players ({statuses.Count} player-days): {rate}");
    }

    private static double StdDev(IReadOnlyList<double> values)
    {
        double mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
    }
}
