using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Redline.Analytics;
using Redline.Analytics.Planning;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Rtp;
using Redline.Api.Views;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Reports;

/// <summary>
/// GET /api/reports/weekly?week= (brief §4.9, §8): a print-friendly summary of one Monday–Sunday week. Everything is
/// worked out from what was recorded on each day, with the same engine as the rest of the app; nothing new is scored.
/// Staff only. The Coach's copy has no check-in compliance and no return-to-play section (health data, brief §2).
/// </summary>
public static class WeeklyReportEndpoints
{
    private const int DaysPerWeek = 7;

    public static void MapWeeklyReportApi(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/reports/weekly", GetWeekly).WithTags("Reports").AddEndpointFilter<CurrentUserFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status400BadRequest);

    /// <param name="week">Any day of the week to report (yyyy-MM-dd); default: the current week.</param>
    private static async Task<Results<Ok<WeeklyReportDto>, ProblemHttpResult>> GetWeekly(string? week, HttpContext http, RedlineDbContext db,
        SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (!user.IsStaff)
        {
            return TypedResults.Problem("The weekly report is for staff.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");
        }
        var data = await cache.GetAsync(ct);
        DateOnly day = data.Today;
        if (!string.IsNullOrEmpty(week) && !DateOnly.TryParseExact(week, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return TypedResults.Problem("Give the week as a date, e.g. 2026-12-07.", statusCode: StatusCodes.Status400BadRequest, title: "Unknown week");
        }
        DateOnly start = MondayOf(day);
        DateOnly firstWeek = MondayOf(data.SeedRun.FirstDate);
        DateOnly currentWeek = MondayOf(data.Today);
        if (start < firstWeek || start > currentWeek)
        {
            return TypedResults.Problem($"Reports cover {firstWeek:yyyy-MM-dd} to the current week.", statusCode: StatusCodes.Status400BadRequest, title: "No data for that week");
        }
        DateOnly end = start.AddDays(DaysPerWeek - 1);
        bool partial = end > data.Today;
        if (partial)
        {
            end = data.Today;
        }

        bool health = user.Role is UserRole.HeadOfPerformance or UserRole.Physio;
        var squad = data.Athletes.Where(a => a.JoinedOn <= end).OrderBy(a => a.ShirtNumber).ToList();
        var players = squad.Select(a => Player(data, a, start, end, health)).ToList();
        List<ReportRtpDto>? rtp = health ? Rtp(data, user, start, end) : null;

        // Return-to-play detail is medical data: every case shown is audited with the athlete's id (POPIA, rule 11).
        foreach (var row in rtp ?? [])
        {
            db.AuditLogs.Add(new AuditLog
            {
                Actor = user.Actor, Role = user.Role.ToString(), Action = "Read", Entity = "WeeklyReport:RtpCase",
                EntityId = row.AthleteId.ToString(CultureInfo.InvariantCulture), TimestampUtc = DateTime.UtcNow,
            });
        }
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new WeeklyReportDto(
            start, end, partial,
            start > firstWeek ? start.AddDays(-DaysPerWeek) : null,
            start < currentWeek ? start.AddDays(DaysPerWeek) : null,
            data.Club.Name, data.Squad.Name, DateTime.UtcNow, user.Role.ToString(),
            Availability(data, squad, start, end, partial),
            Days(data, start, end, health),
            players, health, rtp,
            Notes(health)));
    }

    private static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>An injury is open on a day from the day it happened until the day the player returned (exclusive).</summary>
    private static bool InjuryOpen(SquadData data, int athleteId, DateOnly day) =>
        data.Injuries.Any(i => i.AthleteId == athleteId && i.DateOfInjury <= day && (i.ReturnedOn is null || i.ReturnedOn > day));

    /// <summary>
    /// Out of team training on a past day: an injury was open, unless the case was already in a modified-training stage
    /// (return to participation or sport) on that day. Earlier stages aren't stored, so before the current stage began
    /// the day counts as out: the report never shows an injured player as ready (rule 22).
    /// </summary>
    private static bool OutInjured(SquadData data, int athleteId, DateOnly day)
    {
        var open = data.Injuries.Where(i => i.AthleteId == athleteId && i.DateOfInjury <= day && (i.ReturnedOn is null || i.ReturnedOn > day));
        return open.Any(i => !(i.RtpCase is { Stage: RtpStage.ReturnToParticipation or RtpStage.ReturnToSport } c && c.StageEnteredOn <= day));
    }

    private static ReportAvailabilityDto Availability(SquadData data, List<Athlete> squad, DateOnly start, DateOnly end, bool partial)
    {
        // The current week uses today's availability (as the Command Centre does). Past weeks only have injury dates, so
        // there "available" means no open injury on the last day: that can't tell modified training from unavailable.
        int available = partial
            ? squad.Count(a => a.Status == AvailabilityStatus.Available)
            : squad.Count(a => !InjuryOpen(data, a.Id, end));
        var ids = squad.Select(a => a.Id).ToHashSet();
        int newInjuries = data.Injuries.Count(i => ids.Contains(i.AthleteId) && i.DateOfInjury >= start && i.DateOfInjury <= end);
        int returned = data.Injuries.Count(i => ids.Contains(i.AthleteId) && i.ReturnedOn >= start && i.ReturnedOn <= end);
        string basis = partial ? "Today's availability." : "No open injury on the last day of the week (past weeks can't tell modified training from unavailable).";
        return new ReportAvailabilityDto(squad.Count, available, newInjuries, returned, basis);
    }

    /// <summary>
    /// Each day's team sessions: planned (template RPE × planned duration) vs reported (median of the players who rated
    /// it, consenting players only, rule 20). The Coach doesn't get the count of raters (it could reveal who declined).
    /// </summary>
    private static List<ReportDayDto> Days(SquadData data, DateOnly start, DateOnly end, bool health)
    {
        var days = new List<ReportDayDto>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var sessions = data.Sessions.Where(s => s.Date == date && s.MatchDayCode is not null).OrderBy(s => s.Type == SessionType.Match ? 0 : 1).ThenBy(s => s.Id).ToList();
            var rows = sessions.Select(s =>
            {
                var template = s.Type == SessionType.Match ? PlannerTemplates.Match : PlannerTemplates.All.FirstOrDefault(t => t.Title == s.Title);
                var rated = data.Participations
                    .Where(p => p.SessionId == s.Id && p.Rpe is not null && p.SrpeLoad is not null && data.HasConsent(p.Athlete, ConsentType.GpsPerformance))
                    .ToList();
                double? medianRpe = rated.Count > 0 ? Median(rated.Select(p => (double)p.Rpe!.Value)) : null;
                double? medianAu = rated.Count > 0 ? Median(rated.Select(p => (double)p.SrpeLoad!.Value)) : null;
                double? medianMinutes = rated.Count > 0 ? Median(rated.Select(p => (double)p.DurationMin)) : null;
                int? plannedAu = template is null ? null : Analytics.Load.SessionRpe.Load(template.Rpe, s.PlannedDurationMin);
                return new ReportSessionDto(s.Title, s.Type.ToString(), s.PlannedDurationMin, template?.Rpe, plannedAu,
                    medianRpe, medianMinutes, medianAu, health ? rated.Count : null);
            }).ToList();
            var main = sessions.FirstOrDefault();
            days.Add(new ReportDayDto(date, main?.MatchDayCode is { } code ? SquadOverview.Code(code) : "Off", rows));
        }
        return days;
    }

    private static ReportPlayerDto Player(SquadData data, Athlete a, DateOnly start, DateOnly end, bool health)
    {
        // Readiness per day. Unavailable players are never shown as ready (rule 22): today uses today's availability,
        // past days out with an injury are "not assessed".
        var statuses = new List<string>();
        for (var date = start; date < start.AddDays(DaysPerWeek); date = date.AddDays(1))
        {
            if (date > end || date < a.JoinedOn)
            {
                statuses.Add("");
            }
            else if (date == data.Today)
            {
                statuses.Add(SquadOverview.RawStatus(a, data.Analyse(a, date).Readiness));
            }
            else
            {
                statuses.Add(OutInjured(data, a.Id, date) ? "NotAssessed" : data.Analyse(a, date).Readiness.Status.ToString());
            }
        }

        var participations = data.Participations.Where(p => p.AthleteId == a.Id && p.Session.Date >= start && p.Session.Date <= end).ToList();
        int matchMinutes = participations.Where(p => p.Session.Type == SessionType.Match).Sum(p => p.DurationMin);

        // Load comes from the same daily series as Player 360 (missing ratings imputed, rule 21), and needs GPS &
        // performance consent (rule 20). The Coach never learns that consent is off: just "not available".
        var snapshot = data.Analyse(a, end);
        bool performance = data.HasConsent(a, ConsentType.GpsPerformance);
        double? Sum(DateOnly from, DateOnly to) => performance
            ? Math.Round(snapshot.Load.Daily.Where(d => d.Date >= from && d.Date <= to).Sum(d => d.LoadAu), 0)
            : null;
        // Like with like: a part week is compared with the same days of the week before, and not at all if the player
        // joined during those days.
        int daysCovered = end.DayNumber - start.DayNumber + 1;
        var previousFrom = start.AddDays(-DaysPerWeek);
        var previousTo = start.AddDays(-DaysPerWeek + daysCovered - 1);
        double? previousWeek = a.JoinedOn > previousFrom ? null : Sum(previousFrom, previousTo);
        string loadAvailability = !performance ? (health ? "NotConsented" : "NotAvailable") : participations.Count == 0 ? "NoSessions" : "Available";
        // HSR from the team sessions with a usable GPS record (Good or Fair; a missing vest or a Poor dropout is left out),
        // with the count, so missing data never hides as a low number.
        var teamSessions = participations.Where(p => p.Session.MatchDayCode is not null).Select(p => p.SessionId).ToHashSet();
        var gpsRows = data.Gps.Where(g => g.AthleteId == a.Id && teamSessions.Contains(g.SessionId) && g.DataQuality != DataQuality.Poor).ToList();
        double? hsr = performance ? Math.Round(gpsRows.Sum(g => g.HsrDistanceM), 0) : null;
        int? hsrSessions = performance ? gpsRows.Count : null;
        int? hsrExpected = performance ? teamSessions.Count : null;
        var acwr = snapshot.Load.AcwrEwma;

        int? checkIns = null, expected = null;
        string? checkInState = null;
        if (health)
        {
            bool wellness = data.HasConsent(a, ConsentType.HrvWellness);
            checkInState = wellness ? "Available" : "NotConsented";
            if (wellness)
            {
                // Expected from the later of the week's start, joining, and the current consent grant (days opted out never count as missed).
                var grant = data.Consents.Where(c => c.AthleteId == a.Id && c.ConsentType == ConsentType.HrvWellness)
                    .OrderBy(c => c.TimestampUtc).ThenBy(c => c.Id).LastOrDefault();
                var since = new[] { start, a.JoinedOn, grant is null ? start : DateOnly.FromDateTime(grant.TimestampUtc) }.Max();
                expected = Math.Max(0, end.DayNumber - since.DayNumber + 1);
                checkIns = data.Wellness.Count(w => w.AthleteId == a.Id && w.Date >= since && w.Date <= end);
            }
        }

        // Today's availability next to the name for the current week, as on the Command Centre (rule 22).
        string? availabilityNow = end == data.Today ? a.Status.ToString() : null;
        return new ReportPlayerDto(a.Id, a.FullName, a.ShirtNumber, a.PositionLabel, availabilityNow, statuses, participations.Count, matchMinutes,
            loadAvailability, Sum(start, end), previousWeek, hsr, hsrSessions, hsrExpected,
            acwr.Ratio is { } ratio && acwr.Availability == MetricAvailability.Available ? Math.Round(ratio, 2) : null,
            RoleText.Availability(acwr.Availability, health),
            checkIns, expected, checkInState);
    }

    /// <summary>Cases open at any time in the week, each criterion as % of the player's own reference at the start and end of the week.</summary>
    private static List<ReportRtpDto> Rtp(SquadData data, CurrentUser user, DateOnly start, DateOnly end)
    {
        var cases = data.RtpCases
            .Where(c => c.Injury.DateOfInjury <= end && (c.Injury.ReturnedOn is null || c.Injury.ReturnedOn >= start))
            .OrderBy(c => c.Injury.DateOfInjury).ToList();
        return cases.Select(c =>
        {
            var atEnd = RtpEndpoints.Card(data, c, user, end);
            // The start of the week only makes sense once the injury had happened.
            var dayBefore = start.AddDays(-1);
            var atStart = dayBefore >= c.Injury.DateOfInjury ? RtpEndpoints.Card(data, c, user, dayBefore) : null;
            var criteria = atEnd.Criteria.Select(e => new ReportRtpCriterionDto(e.Label, e.TargetPct,
                atStart?.Criteria.FirstOrDefault(s => s.Id == e.Id)?.ValuePct, e.ValuePct, e.Met)).ToList();
            return new ReportRtpDto(c.Id, atEnd.AthleteId, atEnd.Name, atEnd.Injury?.BodyRegion, atEnd.Stage, atEnd.DaysInStage,
                atEnd.DataAvailability, criteria, atEnd.Closed);
        }).ToList();
    }

    private static List<string> Notes(bool health)
    {
        var notes = new List<string>
        {
            "Readiness statuses start a conversation with the player; they are not a decision to train or rest, and they are not injury predictions.",
            "Load is session RPE × minutes (Foster et al. 2001); missing ratings are estimated from the session's median, as on Player 360. Acute vs chronic load uses EWMA (7 vs 28 days; Williams et al. 2017) and is context, not risk (Impellizzeri et al. 2020).",
            "HSR counts the team sessions with a usable GPS record; \"n of m\" shows when some were missing or unreliable. A player who joined during last week has no last-week comparison.",
            "Planned vs reported: the session template's intended RPE × planned minutes, against the medians of what the players reported (minutes explain most load differences, e.g. substitutes in a match). Coaches' and players' views of a session's intensity often differ (Brink et al. 2014).",
        };
        if (health)
        {
            notes.Add("Check-ins are counted from the day a player joined or switched HRV & wellness consent on; days opted out never count as missed.");
            notes.Add("Return-to-play criteria are staff-set, against each player's own pre-injury values; moving to return to performance needs both sign-offs.");
        }
        return notes;
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        int mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }
}
