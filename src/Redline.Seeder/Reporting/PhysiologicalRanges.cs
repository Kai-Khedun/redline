using Redline.Analytics;
using Redline.Domain;
using Redline.Seeder.Generation;

namespace Redline.Seeder.Reporting;

/// <summary>
/// Hard plausibility rules for generated data. Used by the sanity report (seeder exits non-zero on any violation)
/// and by the seeder tests. Ranges are deliberately generous: they catch unit bugs and impossible values,
/// not natural variation.
/// </summary>
internal static class PhysiologicalRanges
{
    public const int MaxDailySrpeAu = 1_500;
    public const double MaxSessionDistanceM = 14_500;
    /// <summary>38 km/h: faster than any recorded footballer; well under the 12 m/s tracking-error cut-off.</summary>
    public const double MaxRealisticSpeedMs = 10.6;
    public const double MaxMetresPerMinute = 160;

    public static IReadOnlyList<string> Validate(SeedDataset data)
    {
        var problems = new List<string>();
        void Fail(string message)
        {
            if (problems.Count < 50)
            {
                problems.Add(message);
            }
        }

        // --- Internal load (sRPE, Foster 2001)
        foreach (var p in data.Participations)
        {
            string who = $"{p.Athlete.FullName} {p.Session.Date:yyyy-MM-dd} {p.Session.Title}";
            if (p.DurationMin is < 1 or > 130)
            {
                Fail($"Duration {p.DurationMin} min out of range: {who}");
            }
            if (p.Rpe is < 0 or > 10)
            {
                Fail($"RPE {p.Rpe} outside CR-10: {who}");
            }
            if (p.SrpeLoad != p.Rpe * p.DurationMin)
            {
                Fail($"sRPE load {p.SrpeLoad} ≠ RPE × duration: {who}");
            }
        }
        foreach (var athlete in data.Athletes)
        {
            foreach (var (date, load) in data.DailyLoads(athlete).Where(kv => kv.Value > MaxDailySrpeAu))
            {
                Fail($"Daily sRPE {load} AU > {MaxDailySrpeAu}: {athlete.FullName} {date:yyyy-MM-dd}");
            }
        }

        // --- External load (units: metres, m/s)
        var minutesBySessionAthlete = data.Participations.ToDictionary(p => (p.Session, p.Athlete), p => p.DurationMin);
        foreach (var g in data.GpsSummaries)
        {
            string who = $"{g.Athlete.FullName} {g.Session.Date:yyyy-MM-dd} {g.Session.Title}";
            if (g.TotalDistanceM is < 0 or > MaxSessionDistanceM)
            {
                Fail($"Total distance {g.TotalDistanceM} m out of range: {who}");
            }
            if (g.HsrDistanceM < 0 || g.SprintDistanceM < 0 || g.HsrDistanceM + g.SprintDistanceM > g.TotalDistanceM)
            {
                Fail($"HSR/sprint distances inconsistent with total: {who}");
            }
            if (g.MaxSpeedMs <= 0 || g.MaxSpeedMs > MaxRealisticSpeedMs || g.MaxSpeedMs >= AnalyticsDefaults.MaxPlausibleSpeedMs)
            {
                Fail($"Max speed {g.MaxSpeedMs} m/s ({g.MaxSpeedMs * AnalyticsDefaults.KmhPerMs:0.0} km/h) implausible: {who}");
            }
            if (g.HsrDistanceM > 0 && g.MaxSpeedMs <= g.HsrThresholdMs)
            {
                Fail($"HSR distance without exceeding {g.HsrThresholdMs} m/s: {who}");
            }
            if (g.SprintDistanceM > 0 && g.MaxSpeedMs <= g.SprintThresholdMs)
            {
                Fail($"Sprint distance without exceeding {g.SprintThresholdMs} m/s: {who}");
            }
            if (g.Accels is < 0 or > 60 || g.Decels is < 0 or > 60)
            {
                Fail($"Accel/decel counts {g.Accels}/{g.Decels} out of range: {who}");
            }
            if (Math.Abs(g.HsrThresholdMs * AnalyticsDefaults.KmhPerMs - 19.8) > 1e-9 || Math.Abs(g.SprintThresholdMs * AnalyticsDefaults.KmhPerMs - 25.2) > 1e-9)
            {
                Fail($"Speed thresholds not 19.8 / 25.2 km/h: {who}");
            }
            if (g.DecelThresholdMs2 >= 0 || g.AccelMinDurationS <= 0)
            {
                Fail($"Accel/decel thresholds not recorded: {who}");
            }
            if (g.PlayerLoad is not null)
            {
                Fail($"PlayerLoad must not be generated (accelerometer-only): {who}");
            }
            if (minutesBySessionAthlete.TryGetValue((g.Session, g.Athlete), out int minutes) && g.TotalDistanceM / minutes > MaxMetresPerMinute)
            {
                Fail($"Intensity {g.TotalDistanceM / minutes:0} m/min > {MaxMetresPerMinute}: {who}");
            }
            if (!minutesBySessionAthlete.ContainsKey((g.Session, g.Athlete)))
            {
                Fail($"GPS row without a participation: {who}");
            }
        }

        // --- Wellness, HRV, CMJ
        foreach (var w in data.WellnessEntries)
        {
            int[] items = [w.Fatigue, w.Sleep, w.Soreness, w.Stress, w.Mood];
            if (items.Any(i => i is < 1 or > 5))
            {
                Fail($"Wellness item outside 1–5: {w.Athlete.FullName} {w.Date:yyyy-MM-dd}");
            }
        }
        foreach (var h in data.HrvReadings)
        {
            if (h.LnRmssd is < 2.5 or > 5.5 || h.RmssdMs is < 10 or > 250)
            {
                Fail($"lnRMSSD {h.LnRmssd:0.00} (RMSSD {h.RmssdMs} ms) implausible: {h.Athlete.FullName} {h.Date:yyyy-MM-dd}");
            }
            if (Math.Abs(h.LnRmssd - Math.Log(h.RmssdMs)) > 1e-9)
            {
                Fail($"LnRmssd ≠ ln(RmssdMs): {h.Athlete.FullName} {h.Date:yyyy-MM-dd}");
            }
            if (h.RestingHr is < 35 or > 85)
            {
                Fail($"Resting HR {h.RestingHr} bpm implausible: {h.Athlete.FullName} {h.Date:yyyy-MM-dd}");
            }
        }
        foreach (var c in data.CmjTests)
        {
            if (c.JumpHeightCm is < 25 or > 60 || c.RsiMod is < 0.2 or > 0.9)
            {
                Fail($"CMJ {c.JumpHeightCm} cm / RSImod {c.RsiMod} implausible: {c.Athlete.FullName} {c.Date:yyyy-MM-dd}");
            }
        }

        // --- Consent gating (POPIA): no data of a category without consent for it on that date.
        foreach (var athlete in data.Athletes)
        {
            CheckConsentCovers(data, athlete, ConsentType.HrvWellness,
                data.WellnessEntries.Where(w => w.Athlete == athlete).Select(w => w.Date)
                    .Concat(data.HrvReadings.Where(h => h.Athlete == athlete).Select(h => h.Date)), Fail);
            CheckConsentCovers(data, athlete, ConsentType.GpsPerformance,
                data.GpsSummaries.Where(g => g.Athlete == athlete).Select(g => g.Session.Date)
                    .Concat(data.Participations.Where(p => p.Athlete == athlete).Select(p => p.Session.Date))
                    .Concat(data.CmjTests.Where(c => c.Athlete == athlete).Select(c => c.Date)), Fail);
            CheckConsentCovers(data, athlete, ConsentType.HealthMedical,
                data.Injuries.Where(i => i.Athlete == athlete).Select(i => i.DateOfInjury), Fail);
            // Growth data is gated by when Redline received it (academy records can predate joining).
            CheckConsentCovers(data, athlete, ConsentType.HealthMedical,
                data.GrowthMeasurements.Where(g => g.Athlete == athlete).Select(g => DateOnly.FromDateTime(g.RecordedUtc)), Fail);

            if (athlete.IsMinorOn(data.AsOfDate))
            {
                if (!data.Guardians.Any(g => g.Athlete == athlete))
                {
                    Fail($"{athlete.FullName} is under 18 but has no guardian on file.");
                }
                if (data.ConsentRecords.Any(c => c.Athlete == athlete && c.GivenBy != ConsentGivenBy.Guardian))
                {
                    Fail($"{athlete.FullName} is under 18: consent must come from a guardian (POPIA ss34–35).");
                }
            }
        }

        // --- Data must not extend past the as-of date.
        if (data.Sessions.Any(s => s.Date > data.AsOfDate) || data.WellnessEntries.Any(w => w.Date > data.AsOfDate))
        {
            Fail("Data exists after the as-of date.");
        }

        return problems;
    }

    private static void CheckConsentCovers(SeedDataset data, Athlete athlete, ConsentType type, IEnumerable<DateOnly> dates, Action<string> fail)
    {
        var records = data.ConsentRecords
            .Where(c => c.Athlete == athlete && c.ConsentType == type)
            .OrderBy(c => c.TimestampUtc)
            .ToList();
        foreach (var date in dates.Distinct())
        {
            var endOfDay = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
            var current = records.LastOrDefault(c => c.TimestampUtc <= endOfDay);
            if (current?.Granted != true)
            {
                fail($"{type} data for {athlete.FullName} on {date:yyyy-MM-dd} without consent.");
                return;
            }
        }
    }
}
