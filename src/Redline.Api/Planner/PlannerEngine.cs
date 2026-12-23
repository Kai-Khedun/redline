using System.Globalization;
using Redline.Analytics;
using Redline.Analytics.Explain;
using Redline.Analytics.Load;
using Redline.Analytics.Planning;
using Redline.Api.Contracts;
using Redline.Api.Views;

namespace Redline.Api.Planner;

/// <summary>What the planner knows about one player.</summary>
/// <param name="Sessions">The player's real sessions; empty without GPS &amp; performance consent.</param>
/// <param name="HsrPer90M">High-speed running per 90 match minutes (m), or null.</param>
public sealed record PlannerAthleteInput(int AthleteId, string Name, int ShirtNumber, string Status, bool IsUnavailable, bool Consented,
    DateOnly HistoryStart, IReadOnlyList<SessionLoadInput> Sessions, double? HsrPer90M);

/// <summary>Everything a projection needs, taken from the squad's data once.</summary>
/// <param name="Templates">The season's session templates, before any edits by staff.</param>
/// <param name="Athletes">Players in shirt order.</param>
public sealed record PlannerInput(DateOnly Today, IReadOnlyList<PlannerTemplate> Templates, IReadOnlyList<PlannerAthleteInput> Athletes);

/// <summary>
/// Works out the What-If planner's answer: a plan in, a projection per player out. It knows nothing about the web or the
/// database, so the API and the online copy (Redline.Browser, where it runs in the visitor's browser) share it.
/// </summary>
public static class PlannerEngine
{
    /// <summary>The plan covers the next 7 days.</summary>
    public const int PlanDays = 7;

    /// <summary>Past days returned with each projection, for the chart.</summary>
    private const int HistoryDaysShown = 21;

    /// <summary>Longest session a plan may hold (min).</summary>
    private const int MaxDurationMin = 240;

    /// <summary>Projects every player's week, or returns null and says what is wrong with the plan.</summary>
    /// <param name="readsHealthDetail">Whether the reader may know why a player (by id) has no projection.</param>
    public static PlannerResponseDto? Project(PlannerInput input, PlannerRequestDto request, AnalyticsConfig config, Func<int, bool> readsHealthDetail, out string? invalid)
    {
        invalid = Validate(request, input);
        if (invalid is not null)
        {
            return null;
        }
        // The suggestion must use exactly the template values the planner shows (season-derived, then staff edits).
        var edits = (request.Templates ?? []).ToDictionary(e => e.Key, e => e);
        var templates = input.Templates.Select(t => edits.TryGetValue(t.Key, out var e)
            ? t with { DurationMin = e.DurationMin, Rpe = e.Rpe } : t).ToList();
        var byKey = templates.ToDictionary(t => t.Key);
        var defaultMinutes = input.Templates.ToDictionary(t => t.Key, t => t.DurationMin);
        // A template's HSR share is for its default duration; a longer or shorter session scales it.
        double HsrShare(PlannedSessionInput p) => byKey.TryGetValue(p.TemplateKey, out var t) && defaultMinutes.GetValueOrDefault(p.TemplateKey) > 0
            ? t.HsrShareOfMatch * p.DurationMin / defaultMinutes[p.TemplateKey] : 0;

        var results = new List<AthleteProjectionDto>();
        foreach (var athlete in input.Athletes)
        {
            if (athlete.IsUnavailable)
            {
                results.Add(Empty(athlete, "Unavailable"));
                continue;
            }
            var plan = PlanFor(athlete.AthleteId, request);
            var projection = LoadProjection.Project(athlete.Sessions, athlete.HistoryStart, input.Today, plan, config, athlete.Consented, HistoryDaysShown);
            if (projection.Availability != MetricAvailability.Available)
            {
                results.Add(Empty(athlete, AvailabilityText.For(projection.Availability, readsHealthDetail(athlete.AthleteId))));
                continue;
            }
            var suggestion = PlannerSuggestion.Suggest(athlete.Sessions, athlete.HistoryStart, input.Today, plan, templates, config);
            var planned = projection.Days.Where(d => d.IsPlanned).ToList();
            var today = projection.Days.LastOrDefault(d => !d.IsPlanned);
            var end = planned.LastOrDefault();
            double? per90 = athlete.HsrPer90M;
            double? plannedHsr = per90 is { } h ? Math.Round(plan.Sum(p => HsrShare(p) * h)) : null;
            results.Add(new AthleteProjectionDto(
                athlete.AthleteId,
                athlete.Name,
                athlete.ShirtNumber,
                athlete.Status,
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
        return new PlannerResponseDto(
            [.. results.OrderByDescending(r => r.RapidIncreaseDays).ThenByDescending(r => r.AboveTypicalDays).ThenByDescending(r => r.NoteDays)
                .ThenByDescending(r => r.PeakAcwrEwma ?? 0).ThenBy(r => r.ShirtNumber)]);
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

    private static string? Validate(PlannerRequestDto request, PlannerInput input)
    {
        if (request.SquadPlan is null || request.SquadPlan.Count == 0)
        {
            return "The plan needs at least one day.";
        }
        var first = input.Today.AddDays(1);
        var last = input.Today.AddDays(PlanDays);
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
        var ids = input.Athletes.Select(a => a.AthleteId).ToHashSet();
        if (request.Overrides?.FirstOrDefault(o => !ids.Contains(o.AthleteId)) is { } unknown)
        {
            return $"Unknown athlete {unknown.AthleteId}.";
        }
        return null;
    }

    private static bool ValidSession(int duration, int rpe) => duration is >= 0 and <= MaxDurationMin && rpe is >= 0 and <= 10 && !(duration > 0 && rpe == 0);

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

    private static AthleteProjectionDto Empty(PlannerAthleteInput a, string availability) =>
        new(a.AthleteId, a.Name, a.ShirtNumber, availability, null, null, null, null, 0, null, null, 0, 0, 0, 0, 0, null, null, null, [], [], null, null);

    private static double? Round(double? value, int digits) => value is { } v ? Math.Round(v, digits) : null;
}
