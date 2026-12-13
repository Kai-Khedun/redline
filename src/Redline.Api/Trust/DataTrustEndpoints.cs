using Microsoft.AspNetCore.Http.HttpResults;
using Redline.Analytics;
using Redline.Analytics.Readiness;
using Redline.Analytics.Trust;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Trust;

/// <summary>
/// The Data Trust panel (brief §4.8, §8 GET /api/data-trust), for the Head of Performance and the medical team. Bad data
/// creates false flags, so this shows, per athlete, how much of the expected data arrived and which metrics are
/// suppressed today. Consent that is off is shown as such (these roles may see it; coaches never get this view).
/// </summary>
public static class DataTrustEndpoints
{
    /// <summary>GPS issues listed per athlete (most recent first).</summary>
    private const int MaxIssuesShown = 5;

    private const string ScoreFormula =
        "Each athlete: the mean of the shares that apply to them (check-ins done ÷ days, sessions with an RPE ÷ sessions, "
        + "team sessions with a clean GPS record ÷ team sessions). Squad: the mean of the athletes' scores. Redline's own composite, not a published standard.";

    public static void MapDataTrustApi(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/data-trust", GetDataTrust).WithTags("Data trust").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);

    private static async Task<Results<Ok<DataTrustDto>, ProblemHttpResult>> GetDataTrust(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role is not (UserRole.HeadOfPerformance or UserRole.Physio))
        {
            return TypedResults.Problem("Data Trust is for the Head of Performance and the medical team.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");
        }
        var data = await cache.GetAsync(ct);
        var config = data.Config;
        var to = data.Today;
        var from = to.AddDays(-(config.DataTrustWindowDays - 1));
        var athletes = data.Athletes.OrderBy(a => a.ShirtNumber).Select(a => Athlete(data, a, from, to)).ToList();
        var components = athletes.Select(a => new TrustComponents(a.CheckIns.Pct, a.Rpe.Pct, a.Gps.Pct));

        db.AuditLogs.Add(new AuditLog
        {
            Actor = user.Actor, Role = user.Role.ToString(), Action = "Read", Entity = "DataTrust", TimestampUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new DataTrustDto(from, to, config.DataTrustWindowDays, Round(DataTrust.SquadScore(components)), config.DataTrustLowSharePct,
            ScoreFormula, [.. athletes.OrderBy(a => a.Score ?? double.MaxValue).ThenBy(a => a.ShirtNumber)]));
    }

    private static AthleteTrustDto Athlete(SquadData data, Athlete a, DateOnly from, DateOnly to)
    {
        var config = data.Config;
        bool wellness = data.HasConsent(a, ConsentType.HrvWellness);
        bool performance = data.HasConsent(a, ConsentType.GpsPerformance);

        // Counting starts at the latest of: the window, the athlete's join date, and the day the current consent was given.
        // Days the athlete had opted out are never counted as missed.
        DateOnly Start(ConsentType type)
        {
            var since = data.Consents.Where(c => c.AthleteId == a.Id && c.ConsentType == type).OrderBy(c => c.TimestampUtc).ThenBy(c => c.Id)
                .LastOrDefault() is { Granted: true } grant ? DateOnly.FromDateTime(grant.TimestampUtc) : from;
            return new[] { from, a.JoinedOn, since }.Max();
        }

        // Check-ins: one expected per day.
        var start = Start(ConsentType.HrvWellness);
        int expectedDays = Math.Max(0, to.DayNumber - start.DayNumber + 1);
        int checkIns = wellness ? data.Wellness.Count(w => w.AthleteId == a.Id && w.Date >= start && w.Date <= to) : 0;
        var checkInShare = Share(wellness, checkIns, expectedDays);

        // Session RPE and GPS: the sessions the athlete took part in. GPS is expected for team sessions, not individual rehab.
        var performanceStart = Start(ConsentType.GpsPerformance);
        var attended = performance
            ? data.Participations.Where(p => p.AthleteId == a.Id && p.Session.Date >= performanceStart && p.Session.Date <= to).ToList()
            : [];
        var rpeShare = Share(performance, attended.Count(p => p.Rpe is not null), attended.Count);
        var gps = data.Gps.Where(g => g.AthleteId == a.Id).ToDictionary(g => g.SessionId);
        var team = attended.Where(p => p.Session.Type != SessionType.Rehab).OrderByDescending(p => p.Session.Date).ToList();
        var gpsShare = Share(performance, team.Count(p => gps.TryGetValue(p.SessionId, out var g) && g.DataQuality == DataQuality.Good), team.Count);
        var issues = team
            .Select(p => (p.Session, Quality: gps.TryGetValue(p.SessionId, out var g) ? g.DataQuality.ToString() : "Missing"))
            .Where(x => x.Quality != nameof(DataQuality.Good)).Take(MaxIssuesShown)
            .Select(x => new GpsIssueDto(x.Session.Date, x.Session.Title, x.Quality)).ToList();

        var today = data.Analyse(a, to);
        var score = DataTrust.AthleteScore(new TrustComponents(checkInShare.Pct, rpeShare.Pct, gpsShare.Pct));
        return new AthleteTrustDto(a.Id, a.FullName, a.ShirtNumber, a.PositionLabel, Round(score), checkInShare, rpeShare, gpsShare,
            today.Load.Daily.Count, Suppressed(today, config), issues);

        TrustShareDto Share(bool consented, int done, int expected)
        {
            if (!consented)
            {
                return new TrustShareDto("NotConsented", null, 0, 0, false);
            }
            var pct = DataTrust.CompliancePct(done, expected);
            return new TrustShareDto(pct is null ? "NothingExpected" : "Available", Round(pct), done, expected, DataTrust.IsLow(pct, config));
        }
    }

    /// <summary>Every metric that isn't shown today, with the reason in numbers ("9 of 14 entries").</summary>
    private static List<SuppressedMetricDto> Suppressed(AthleteDaySnapshot today, AnalyticsConfig config)
    {
        var list = new List<SuppressedMetricDto>();
        void Add(string metric, MetricAvailability availability, HistoryProgress progress)
        {
            if (availability == MetricAvailability.Available)
            {
                return;
            }
            string detail = availability switch
            {
                MetricAvailability.NotConsented => "consent is off",
                MetricAvailability.NoRecentData => "no recent reading",
                MetricAvailability.NotApplicable => "not defined (e.g. no variation yet)",
                _ => $"{progress.Have} of {progress.Need} {progress.Unit}",
            };
            list.Add(new SuppressedMetricDto(metric, availability.ToString(), detail));
        }
        Add("Acute vs chronic load", today.Load.AcwrEwma.Availability, today.Load.AcwrEwma.History);
        if (today.Load.IsLowCompliance)
        {
            list.Add(new SuppressedMetricDto("Load ratios", "LowCompliance",
                $"RPE on {Math.Round(today.Load.RpeCompliancePct)}% of sessions (greyed out below {config.MinRpeCompliancePct}%)"));
        }
        Add("Wellness", today.Wellness.Availability, today.Wellness.Baseline);
        Add("HRV", today.Hrv.Availability, today.Hrv.BaselineValues);
        Add("CMJ", today.Cmj.Availability, today.Cmj.Baseline);
        if (today.Readiness.Status == ReadinessStatus.InsufficientData)
        {
            list.Add(new SuppressedMetricDto("Readiness", "InsufficientData", "two or more domains unavailable"));
        }
        return list;
    }

    private static double? Round(double? value) => value is { } v ? Math.Round(v, 0) : null;
}
