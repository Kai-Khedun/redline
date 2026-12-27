using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Redline.Analytics.Explain;
using Redline.Analytics.Load;
using Redline.Analytics.Planning;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Api.Views;
using Redline.Domain;

namespace Redline.Api.Planner;

/// <summary>
/// The What-If planner (brief §4.4, §8: POST /api/planner/project). Projections run the analytics engine's own load
/// code over history + plan, so they are the same maths as Player 360. Staff only; load data only (no health detail).
/// </summary>
public static class PlannerEndpoints
{
    /// <summary>A match appearance of at least this long counts as "started" (and feeds HSR per 90).</summary>
    private const int StartedMinutes = 45;

    /// <summary>Shown in the UI next to the per-player defaults.</summary>
    public const string DefaultsRule =
        "Match day follows each player's minutes in the last match: 45+ minutes → Match, fewer → Match (sub), not used → Off; " +
        "players who didn't play 45+ minutes do an MD+1 top-up instead of recovery, as in the season so far. Change any player in their row.";

    public static void MapPlannerApi(this IEndpointRouteBuilder app)
    {
        var planner = app.MapGroup("/api/planner").WithTags("Planner").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest);
        planner.MapGet("/", GetSetup);
        planner.MapPost("/project", Project);
    }

    private static async Task<Results<Ok<PlannerSetupDto>, ProblemHttpResult>> GetSetup(HttpContext http, SquadDataCache cache, CancellationToken ct)
    {
        if (Denied(http) is { } denied)
        {
            return denied;
        }
        var data = await cache.GetAsync(ct);
        var c = data.Config;
        var templates = SeasonTemplates(data);
        var days = Enumerable.Range(1, PlannerEngine.PlanDays).Select(i => data.Today.AddDays(i)).Select(date =>
            new PlannerDayDto(date, data.Planned.Where(p => p.Date == date && p.AthleteId is null).Select(p => p.TemplateKey).FirstOrDefault() ?? PlannerTemplates.Off.Key)).ToList();
        return TypedResults.Ok(new PlannerSetupDto(
            data.Today,
            days,
            [.. templates.Select(t => new PlannerTemplateDto(t.Template.Key, t.Template.Title, t.Template.MatchDayCode, t.Template.DurationMin, t.Template.Rpe,
                t.Template.ExpectedLoadAu, Math.Round(t.Template.HsrShareOfMatch * 100), t.Template.IsMatch, PlainWords.Effort(t.Template.Rpe), t.Source))],
            [.. data.Athletes.OrderBy(a => a.ShirtNumber).Select(a => new PlannerAthleteDto(a.Id, a.FullName, a.ShirtNumber, a.Position.ToString(), a.Status.ToString()))],
            new PlannerBandsDto(c.AcwrTypicalRangeLow, c.AcwrTypicalRangeHigh, c.AcwrReviewThreshold, c.WeekChangeReviewPct, c.MonotonyHeuristicThreshold, c.MinChronicHistoryDays),
            PlannerSuggestion.Rule,
            MatchDayDefaults(data, days, templates.Select(t => t.Template).ToList()),
            DefaultsRule));
    }

    private static async Task<Results<Ok<PlannerResponseDto>, ProblemHttpResult>> Project(PlannerRequestDto request, HttpContext http, SquadDataCache cache, CancellationToken ct)
    {
        if (Denied(http) is { } denied)
        {
            return denied;
        }
        var user = CurrentUserFilter.Current(http);
        var data = await cache.GetAsync(ct);
        var response = PlannerEngine.Project(InputFrom(data), request, data.Config, user.CanReadHealthDetail, out string? invalid);
        return response is null
            ? TypedResults.Problem(invalid, statusCode: StatusCodes.Status400BadRequest, title: "Invalid plan")
            : TypedResults.Ok(response);
    }

    /// <summary>What the planner needs from the squad's data: load history only, and none for a player who hasn't agreed to it or whose week the medical team plans.</summary>
    public static PlannerInput InputFrom(SquadData data)
    {
        var hsrPer90 = HsrPer90ByAthlete(data);
        return new PlannerInput(data.Today, [.. SeasonTemplates(data).Select(t => t.Template)], [.. data.Athletes.OrderBy(a => a.ShirtNumber).Select(a =>
        {
            var input = data.InputFor(a, data.Today);
            return new PlannerAthleteInput(a.Id, a.FullName, a.ShirtNumber, a.Status.ToString(), a.Status == AvailabilityStatus.Unavailable,
                input.PerformanceConsented, input.HistoryStart, input.PerformanceConsented && a.Status != AvailabilityStatus.Unavailable ? input.Sessions : [],
                hsrPer90.TryGetValue(a.Id, out double own) ? own : null);
        })]);
    }

    /// <summary>
    /// Templates with the match templates set from this season's own appearances (so a projected match carries the load
    /// players actually log): 45+ minutes → Match, 1–44 → Match (sub), each = mean minutes × mean RPE of those appearances.
    /// Training templates keep the club's defaults.
    /// </summary>
    private static List<(PlannerTemplate Template, string Source)> SeasonTemplates(SquadData data)
    {
        var matches = data.Sessions.Where(s => s.Type == SessionType.Match && s.MatchDayCode == MatchDayCode.MD).Select(s => s.Id).ToHashSet();
        var consented = Consented(data);
        var rated = data.Participations.Where(p => matches.Contains(p.SessionId) && consented.Contains(p.AthleteId) && p.Rpe is not null && p.DurationMin > 0).ToList();
        (PlannerTemplate, string) FromSeason(PlannerTemplate fallback, Func<int, bool> minutes, string what)
        {
            var group = rated.Where(p => minutes(p.DurationMin)).ToList();
            if (group.Count == 0)
            {
                return (fallback, "Club template");
            }
            int duration = (int)Math.Round(group.Average(p => p.DurationMin));
            int rpe = (int)Math.Round(group.Average(p => p.Rpe!.Value));
            return (fallback with { DurationMin = duration, Rpe = rpe },
                string.Create(CultureInfo.InvariantCulture, $"This season's {what}: {group.Count} appearances, mean {group.Average(p => p.DurationMin):0}′ × RPE {group.Average(p => p.Rpe!.Value):0.0}"));
        }
        return [.. PlannerTemplates.All.Select(t =>
            t.Key == PlannerTemplates.Match.Key ? FromSeason(t, m => m >= StartedMinutes, "45+ minute appearances")
            : t.Key == PlannerTemplates.MatchSub.Key ? FromSeason(t, m => m < StartedMinutes, "substitute appearances")
            : (t, "Club template"))
            .OrderByDescending(t => t.Item1.ExpectedLoadAu)];
    }

    /// <summary>
    /// Per-player defaults for planned match days and the day after, from each player's minutes in the last match
    /// (see <see cref="DefaultsRule"/>). If today was a match, tomorrow is its MD+1. Players who started keep the squad plan.
    /// </summary>
    private static List<PlannerOverrideDto> MatchDayDefaults(SquadData data, List<PlannerDayDto> days, List<PlannerTemplate> templates)
    {
        var lastMatch = data.Sessions.Where(s => s.Type == SessionType.Match && s.MatchDayCode == MatchDayCode.MD && s.Date <= data.Today)
            .OrderByDescending(s => s.Date).FirstOrDefault();
        if (lastMatch is null)
        {
            return [];
        }
        var byKey = templates.ToDictionary(t => t.Key);
        var sub = byKey[PlannerTemplates.MatchSub.Key];
        var topUp = byKey[PlannerTemplates.TopUp.Key];
        var off = byKey[PlannerTemplates.Off.Key];
        var minutes = data.Participations.Where(p => p.SessionId == lastMatch.Id).ToDictionary(p => p.AthleteId, p => p.DurationMin);
        bool todayWasMatch = lastMatch.Date == data.Today;
        var defaults = new List<PlannerOverrideDto>();
        foreach (var athlete in data.Athletes.Where(a => a.Status != AvailabilityStatus.Unavailable).OrderBy(a => a.ShirtNumber))
        {
            int played = minutes.GetValueOrDefault(athlete.Id);
            if (played >= StartedMinutes)
            {
                continue;
            }
            void TopUpAfterMatch(int index)
            {
                if (index < days.Count && days[index].DefaultTemplateKey == PlannerTemplates.Recovery.Key)
                {
                    defaults.Add(new PlannerOverrideDto(athlete.Id, days[index].Date, topUp.Key, topUp.DurationMin, topUp.Rpe));
                }
            }
            if (todayWasMatch)
            {
                TopUpAfterMatch(0);
            }
            for (int i = 0; i < days.Count; i++)
            {
                if (days[i].DefaultTemplateKey == PlannerTemplates.Match.Key)
                {
                    var matchDay = played > 0 ? sub : off;
                    defaults.Add(new PlannerOverrideDto(athlete.Id, days[i].Date, matchDay.Key, matchDay.DurationMin, matchDay.Rpe));
                    TopUpAfterMatch(i + 1);
                }
            }
        }
        return defaults;
    }

    /// <summary>
    /// HSR per 90 match minutes for each athlete: their own (appearances of 45+ min), else their position group's mean.
    /// Goalkeepers and centre-backs run far less than wingers, so one squad figure would mislead.
    /// </summary>
    private static Dictionary<int, double> HsrPer90ByAthlete(SquadData data)
    {
        var matches = data.Sessions.Where(s => s.Type == SessionType.Match && s.MatchDayCode == MatchDayCode.MD).Select(s => s.Id).ToHashSet();
        var consented = Consented(data);
        var minutes = data.Participations.Where(p => matches.Contains(p.SessionId) && consented.Contains(p.AthleteId))
            .ToDictionary(p => (p.SessionId, p.AthleteId), p => p.DurationMin);
        var per90 = data.Gps
            .Where(g => matches.Contains(g.SessionId) && g.DataQuality != DataQuality.Poor && minutes.TryGetValue((g.SessionId, g.AthleteId), out int m) && m >= StartedMinutes)
            .GroupBy(g => g.AthleteId)
            .ToDictionary(g => g.Key, g => g.Average(x => x.HsrDistanceM * 90 / minutes[(x.SessionId, x.AthleteId)]));
        var byPosition = data.Athletes.Where(a => per90.ContainsKey(a.Id)).GroupBy(a => a.Position).ToDictionary(g => g.Key, g => g.Average(a => per90[a.Id]));
        return data.Athletes
            .Where(a => per90.ContainsKey(a.Id) || byPosition.ContainsKey(a.Position))
            .ToDictionary(a => a.Id, a => per90.TryGetValue(a.Id, out var own) ? own : byPosition[a.Position]);
    }

    /// <summary>Athletes whose GPS &amp; performance data may be used today: only they feed squad averages.</summary>
    private static HashSet<int> Consented(SquadData data) =>
        [.. data.Athletes.Where(a => data.HasConsent(a, ConsentType.GpsPerformance)).Select(a => a.Id)];

    private static ProblemHttpResult? Denied(HttpContext http) =>
        CurrentUserFilter.Current(http).CanReadSquad
            ? null
            : TypedResults.Problem("Athletes can only see their own data.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");
}
