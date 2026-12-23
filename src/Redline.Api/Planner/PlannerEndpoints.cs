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
    /// <summary>The plan covers the next 7 days.</summary>
    public const int PlanDays = 7;

    /// <summary>Past days returned with each projection, for the chart.</summary>
    private const int HistoryDaysShown = 21;

    /// <summary>Longest session a plan may hold (min).</summary>
    private const int MaxDurationMin = 240;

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
        var days = Enumerable.Range(1, PlanDays).Select(i => data.Today.AddDays(i)).Select(date =>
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
        if (Validate(request, data) is { } invalid)
        {
            return TypedResults.Problem(invalid, statusCode: StatusCodes.Status400BadRequest, title: "Invalid plan");
        }
        // The suggestion must use exactly the template values the planner shows (season-derived, then staff edits).
        var edits = (request.Templates ?? []).ToDictionary(e => e.Key, e => e);
        var templates = SeasonTemplates(data).Select(t => edits.TryGetValue(t.Template.Key, out var e)
            ? t.Template with { DurationMin = e.DurationMin, Rpe = e.Rpe } : t.Template).ToList();
        var byKey = templates.ToDictionary(t => t.Key);
        var defaultMinutes = SeasonTemplates(data).ToDictionary(t => t.Template.Key, t => t.Template.DurationMin);
        var hsrPer90 = HsrPer90ByAthlete(data);
        // A template's HSR share is for its default duration; a longer or shorter session scales it.
        double HsrShare(PlannedSessionInput p) => byKey.TryGetValue(p.TemplateKey, out var t) && defaultMinutes.GetValueOrDefault(p.TemplateKey) > 0
            ? t.HsrShareOfMatch * p.DurationMin / defaultMinutes[p.TemplateKey] : 0;

        var results = new List<AthleteProjectionDto>();
        foreach (var athlete in data.Athletes.OrderBy(a => a.ShirtNumber))
        {
            if (athlete.Status == AvailabilityStatus.Unavailable)
            {
                results.Add(Empty(athlete, "Unavailable"));
                continue;
            }
            var input = data.InputFor(athlete, data.Today);
            var plan = PlanFor(athlete.Id, request);
            var projection = LoadProjection.Project(input.Sessions, input.HistoryStart, data.Today, plan, data.Config, input.PerformanceConsented, HistoryDaysShown);
            if (projection.Availability != Redline.Analytics.MetricAvailability.Available)
            {
                results.Add(Empty(athlete, RoleText.Availability(projection.Availability, user.CanReadHealthDetail(athlete.Id))));
                continue;
            }
            var suggestion = PlannerSuggestion.Suggest(input.Sessions, input.HistoryStart, data.Today, plan, templates, data.Config);
            var planned = projection.Days.Where(d => d.IsPlanned).ToList();
            var today = projection.Days.LastOrDefault(d => !d.IsPlanned);
            var end = planned.LastOrDefault();
            double? per90 = hsrPer90.TryGetValue(athlete.Id, out var own) ? own : null;
            double? plannedHsr = per90 is { } h ? Math.Round(plan.Sum(p => HsrShare(p) * h)) : null;
            results.Add(new AthleteProjectionDto(
                athlete.Id,
                athlete.FullName,
                athlete.ShirtNumber,
                athlete.Status.ToString(),
                Round(today?.AcwrEwma, 2),
                Round(projection.PeakAcwrEwma, 2),
                Round(end?.AcwrEwma, 2),
                Round(end?.AcwrUncoupled, 2),
                projection.PlannedLoadAu,
                Round(end?.Monotony, 2),
                Round(end?.StrainAu, 0),
                projection.FlaggedPlannedDays,
                projection.AboveTypicalPlannedDays,
                projection.RapidIncreasePlannedDays,
                projection.BelowTypicalPlannedDays,
                planned.Count(d => d.Flags.Any(f => f.Kind is LoadFlagKind.WeekChange or LoadFlagKind.Monotony)),
                projection.ChronicHistory.Remaining,
                per90 is { } p90 ? Math.Round(p90) : null,
                plannedHsr,
                [.. planned.SelectMany(d => d.Flags.Select(f => new ProjectedFlagDto(d.Date, f.Kind.ToString(), Math.Round(f.Value, 2), f.Threshold, LoadText.Describe(f))))],
                [.. projection.Days.Select(d => new ProjectedDayDto(d.Date, d.IsPlanned, d.TemplateKey, d.LoadAu,
                    Round(d.AcuteEwmaAu, 1), Round(d.ChronicEwmaAu, 1), Round(d.AcwrEwma, 2), d.Band?.ToString(), Round(d.AcwrUncoupled, 2)))],
                suggestion is null ? null : SuggestionDto(suggestion, byKey),
                suggestion is null && projection.AboveTypicalPlannedDays > 0 ? NoSuggestionReason(planned, byKey) : null));
        }
        // Highlighted athletes first (days over the review marker, then above the typical range), then notes, then the peak.
        return TypedResults.Ok(new PlannerResponseDto(
            [.. results.OrderByDescending(r => r.RapidIncreaseDays).ThenByDescending(r => r.AboveTypicalDays).ThenByDescending(r => r.NoteDays)
                .ThenByDescending(r => r.PeakAcwrEwma ?? 0).ThenBy(r => r.ShirtNumber)]));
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

    /// <summary>The squad plan with this athlete's overrides applied (one session per day).</summary>
    private static List<PlannedSessionInput> PlanFor(int athleteId, PlannerRequestDto request)
    {
        var byDay = request.SquadPlan.ToDictionary(p => p.Date, p => new PlannedSessionInput(p.Date, p.TemplateKey, p.DurationMin, p.Rpe));
        foreach (var o in request.Overrides?.Where(o => o.AthleteId == athleteId) ?? [])
        {
            byDay[o.Date] = new PlannedSessionInput(o.Date, o.TemplateKey, o.DurationMin, o.Rpe);
        }
        return [.. byDay.Values.OrderBy(p => p.Date)];
    }

    private static string? Validate(PlannerRequestDto request, SquadData data)
    {
        if (request.SquadPlan is null || request.SquadPlan.Count == 0)
        {
            return "The plan needs at least one day.";
        }
        var first = data.Today.AddDays(1);
        var last = data.Today.AddDays(PlanDays);
        var sessions = request.SquadPlan.Select(p => (p.Date, p.TemplateKey, p.DurationMin, p.Rpe))
            .Concat((request.Overrides ?? []).Select(o => (o.Date, o.TemplateKey, o.DurationMin, o.Rpe)));
        foreach (var (date, key, duration, rpe) in sessions)
        {
            if (date < first || date > last)
            {
                return $"Planned dates must be between {first:yyyy-MM-dd} and {last:yyyy-MM-dd} ({date:yyyy-MM-dd} is not).";
            }
            if (string.IsNullOrWhiteSpace(key))
            {
                return "Every planned session needs a template.";
            }
            if (!ValidSession(duration, rpe))
            {
                return $"Duration must be 0–{MaxDurationMin} min and RPE 0–10 (a session with minutes needs an RPE above 0).";
            }
        }
        if (request.SquadPlan.GroupBy(p => p.Date).Any(g => g.Count() > 1))
        {
            return "One squad session per day.";
        }
        var known = PlannerTemplates.All.Select(t => t.Key).ToHashSet();
        if ((request.Templates ?? []).FirstOrDefault(t => !known.Contains(t.Key) || t.DurationMin < 1 || !ValidSession(t.DurationMin, t.Rpe)) is { } badTemplate)
        {
            return $"Template '{badTemplate.Key}' needs a known key, 1–{MaxDurationMin} min and an RPE of 1–10.";
        }
        var ids = data.Athletes.Select(a => a.Id).ToHashSet();
        if (request.Overrides?.FirstOrDefault(o => !ids.Contains(o.AthleteId)) is { } unknown)
        {
            return $"Unknown athlete {unknown.AthleteId}.";
        }
        return null;
    }

    private static bool ValidSession(int duration, int rpe) => duration is >= 0 and <= MaxDurationMin && rpe is >= 0 and <= 10 && !(duration > 0 && rpe == 0);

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
            .Where(g => matches.Contains(g.SessionId) && minutes.TryGetValue((g.SessionId, g.AthleteId), out int m) && m >= StartedMinutes)
            .GroupBy(g => g.AthleteId)
            .ToDictionary(g => g.Key, g => g.Average(x => x.HsrDistanceM * 90 / minutes[(x.SessionId, x.AthleteId)]));
        var byPosition = data.Athletes.Where(a => per90.ContainsKey(a.Id)).GroupBy(a => a.Position).ToDictionary(g => g.Key, g => g.Average(a => per90[a.Id]));
        return data.Athletes
            .Where(a => per90.ContainsKey(a.Id) || byPosition.ContainsKey(a.Position))
            .ToDictionary(a => a.Id, a => per90.TryGetValue(a.Id, out var own) ? own : byPosition[a.Position]);
    }

    /// <summary>Athletes whose GPS &amp; performance data may be used today (rule 20): only they feed squad averages.</summary>
    private static HashSet<int> Consented(SquadData data) =>
        [.. data.Athletes.Where(a => data.HasConsent(a, ConsentType.GpsPerformance)).Select(a => a.Id)];

    private static PlanSuggestionDto SuggestionDto(PlanSuggestion s, Dictionary<string, PlannerTemplate> templates)
    {
        string Title(string key) => templates.TryGetValue(key, out var t) ? t.Title : key;
        string day = s.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        var changes = new List<string>();
        if (s.Before.RapidIncreaseDays != s.After.RapidIncreaseDays)
        {
            changes.Add($"days above the review marker {s.Before.RapidIncreaseDays} → {s.After.RapidIncreaseDays}");
        }
        if (s.Before.AboveTypicalDays != s.After.AboveTypicalDays)
        {
            changes.Add($"days above the typical range {s.Before.AboveTypicalDays} → {s.After.AboveTypicalDays}");
        }
        if (s.Before.FlaggedDays != s.After.FlaggedDays)
        {
            changes.Add($"days with a flag or note {s.Before.FlaggedDays} → {s.After.FlaggedDays}");
        }
        string peak = s.PeakAcwrBefore is { } b && s.PeakAcwrAfter is { } a
            ? FormattableString.Invariant($"; projected peak acute:chronic (EWMA) {b:0.00} → {a:0.00}")
            : "";
        string text = FormattableString.Invariant(
            $"Swap {day} {Title(s.FromTemplateKey)} ({s.FromLoadAu} AU) for {Title(s.ToTemplateKey)} ({s.ToLoadAu} AU): {string.Join("; ", changes)}{peak}.");
        return new PlanSuggestionDto(s.Date, s.FromTemplateKey, s.ToTemplateKey, s.FromLoadAu, s.ToLoadAu,
            s.Before.RapidIncreaseDays, s.After.RapidIncreaseDays, s.Before.AboveTypicalDays, s.After.AboveTypicalDays,
            s.Before.FlaggedDays, s.After.FlaggedDays, Round(s.PeakAcwrBefore, 2), Round(s.PeakAcwrAfter, 2), text);
    }

    /// <summary>Why a highlighted player gets no suggestion, from the plan itself (never a guess about the past).</summary>
    private static string NoSuggestionReason(List<ProjectedDay> planned, Dictionary<string, PlannerTemplate> templates)
    {
        var above = planned.Where(d => d.Band is AcwrBand.AboveTypical or AcwrBand.RapidIncrease).ToList();
        var matchDay = above.FirstOrDefault(d => d.TemplateKey is { } key && templates.TryGetValue(key, out var t) && t.IsMatch);
        if (matchDay is not null)
        {
            return FormattableString.Invariant(
                $"A day above the typical range is the match on {matchDay.Date:ddd d MMM} ({matchDay.AcwrEwma:0.00}). Selection is the coach's call: try Match (sub) in this player's row to compare.");
        }
        return "No swap of one training session for a lighter one reduces the days above the typical range without raising the peak or adding a day below it.";
    }

    private static AthleteProjectionDto Empty(Athlete a, string availability) =>
        new(a.Id, a.FullName, a.ShirtNumber, availability, null, null, null, null, 0, null, null, 0, 0, 0, 0, 0, null, null, null, [], [], null, null);

    private static double? Round(double? value, int digits) => value is { } v ? Math.Round(v, digits) : null;

    private static ProblemHttpResult? Denied(HttpContext http) =>
        CurrentUserFilter.Current(http).CanReadSquad
            ? null
            : TypedResults.Problem("Athletes can only see their own data.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");
}
