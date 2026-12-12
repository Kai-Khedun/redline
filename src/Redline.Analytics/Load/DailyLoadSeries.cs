namespace Redline.Analytics.Load;

/// <summary>One session for one athlete. <paramref name="Rpe"/> is null when the athlete trained but gave no rating.</summary>
/// <param name="Date">Session date.</param>
/// <param name="DurationMin">Minutes the athlete took part.</param>
/// <param name="Rpe">CR-10 rating (0–10), or null when missing.</param>
/// <param name="SessionMedianRpe">Median RPE of the squad mates who rated this same session (used only to impute a missing RPE).</param>
public sealed record SessionLoadInput(DateOnly Date, int DurationMin, int? Rpe, double? SessionMedianRpe = null);

/// <summary>Total internal load for one calendar day.</summary>
/// <param name="Date">Calendar date.</param>
/// <param name="LoadAu">Σ sRPE load that day (AU), imputed sessions included.</param>
/// <param name="RatedSessions">Sessions with an RPE.</param>
/// <param name="ImputedSessions">Sessions whose RPE was missing and whose load was imputed.</param>
public sealed record DailyLoad(DateOnly Date, double LoadAu, int RatedSessions, int ImputedSessions)
{
    /// <summary>A day with no sessions: load 0 (a rest day is 0, not missing).</summary>
    public bool IsRestDay => RatedSessions + ImputedSessions == 0;
}

/// <summary>Session-RPE internal load (Foster et al. 2001, J Strength Cond Res 15(1):109–115).</summary>
public static class SessionRpe
{
    /// <summary>
    /// sRPE load (AU) = RPE (CR-10, 0–10, collected ~30 min after the session) × duration (min).
    /// Worked example (Haddad et al. 2017): RPE 4 × 87 min = 348 AU.
    /// </summary>
    /// <param name="rpe">CR-10 rating, 0–10.</param>
    /// <param name="durationMin">Duration in minutes, ≥ 1.</param>
    public static int Load(int rpe, int durationMin)
    {
        if (rpe is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(rpe), rpe, "RPE must be on the CR-10 scale (0–10).");
        }
        if (durationMin < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(durationMin), durationMin, "Duration must be at least 1 minute.");
        }
        return rpe * durationMin;
    }
}

/// <summary>Builds the daily load series every load metric reads from.</summary>
public static class DailyLoadSeries
{
    /// <summary>
    /// One <see cref="DailyLoad"/> per calendar day from <paramref name="historyStart"/> to <paramref name="asOf"/> (inclusive).
    ///   daily_load = Σ sRPE load of that day's sessions (Afonso et al. 2021); a day without sessions = 0 (rest day).
    ///   A session with a missing RPE is NOT 0: the RPE is imputed and multiplied by the athlete's own duration
    ///   (Benson et al. 2021, J Sports Sci Med 20:188 — same-session team values imputed best):
    ///     imputed RPE = median RPE of squad mates in the same session, else the athlete's own median RPE over the
    ///     previous 28 days. Only past data is used, so earlier days never change. With neither, the load is unknown
    ///     and counts as 0, but the session stays marked as imputed (and compliance greys the ratios out).
    /// </summary>
    /// <param name="sessions">The athlete's sessions (any order; outside the range are ignored).</param>
    /// <param name="historyStart">First day of the athlete's history (e.g. the day they joined).</param>
    /// <param name="asOf">Last day, inclusive (the demo's "today", end of day).</param>
    /// <param name="config">Thresholds (imputation window).</param>
    public static IReadOnlyList<DailyLoad> Build(IEnumerable<SessionLoadInput> sessions, DateOnly historyStart, DateOnly asOf, AnalyticsConfig config)
    {
        if (asOf < historyStart)
        {
            return [];
        }
        var inRange = sessions.Where(s => s.Date >= historyStart && s.Date <= asOf).ToList();
        var rated = inRange.Where(s => s.Rpe is not null).Select(s => (s.Date, Rpe: (double)s.Rpe!.Value)).ToList();

        var days = new List<DailyLoad>();
        for (var date = historyStart; date <= asOf; date = date.AddDays(1))
        {
            var today = inRange.Where(s => s.Date == date).ToList();
            double load = 0;
            int ratedCount = 0;
            int imputedCount = 0;
            foreach (var session in today)
            {
                if (session.Rpe is int rpe)
                {
                    load += SessionRpe.Load(rpe, session.DurationMin);
                    ratedCount++;
                }
                else
                {
                    double? imputedRpe = session.SessionMedianRpe ?? OwnMedianRpe(rated, date, config.ImputationWindowDays);
                    load += (imputedRpe ?? 0) * session.DurationMin;
                    imputedCount++;
                }
            }
            days.Add(new DailyLoad(date, load, ratedCount, imputedCount));
        }
        return days;
    }

    /// <summary>The athlete's median RPE in [date − window, date − 1], or null if they rated nothing in that window.</summary>
    private static double? OwnMedianRpe(List<(DateOnly Date, double Rpe)> rated, DateOnly date, int windowDays)
    {
        var window = rated.Where(r => r.Date < date && r.Date >= date.AddDays(-windowDays)).Select(r => r.Rpe).ToList();
        return window.Count > 0 ? Stats.Median(window) : null;
    }
}
