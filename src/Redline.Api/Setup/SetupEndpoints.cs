using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Setup;

/// <summary>
/// Staff setup (brief §4.5 staff steps 2–3, §8): roster CSV import with a mapping preview and inline validation, and the
/// squad's thresholds. Both are for the Head of Performance; every write is audited.
/// </summary>
public static class SetupEndpoints
{
    /// <summary>Thresholds no part of the demo reads yet: listed so staff see them, marked so nobody thinks they act.</summary>
    private static readonly IReadOnlySet<string> NotAppliedYet = new HashSet<string>
    {
        // Individualised sprint zones need each player's raw positions and a tested MSS. Only The Pulse has raw positions,
        // and its open-data players have no MSS test, so live zones stay absolute.
        ConfigKeys.GpsIndividualSprintShareOfMss,
    };

    /// <summary>
    /// Speed and acceleration zones act on the match replay and on new vest imports only: stored sessions keep the threshold they were
    /// computed with (each GPS row stores its own), so changing one never rewrites history.
    /// </summary>
    private static readonly IReadOnlySet<string> PulseOnly = new HashSet<string>
    {
        ConfigKeys.GpsHsrThresholdMs, ConfigKeys.GpsHsrMinDwellS, ConfigKeys.GpsSprintThresholdMs, ConfigKeys.GpsSprintMinDwellS,
        ConfigKeys.GpsAccelThresholdMs2, ConfigKeys.GpsDecelThresholdMs2, ConfigKeys.GpsAccelMinDurationS,
    };

    private static readonly Dictionary<string, string> GroupTitles = new()
    {
        ["Gps"] = "Speed zones and GPS", ["Load"] = "Training load", ["Wellness"] = "Wellness", ["Hrv"] = "HRV",
        ["Cmj"] = "Jump tests (CMJ)", ["Stats"] = "Meaningful change", ["Readiness"] = "Readiness rules and weights",
        ["Growth"] = "Youth growth", ["Rtp"] = "Return to play", ["Trust"] = "Data trust",
    };

    /// <summary>Words in a key that mean the value is a count or a number of days.</summary>
    private static readonly string[] WholeNumberWords = ["Days", "Tests", "Sessions", "Entries", "Values", "Matches", "Minutes"];

    public static void MapSetupApi(this IEndpointRouteBuilder app)
    {
        var setup = app.MapGroup("/api").WithTags("Staff setup").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status400BadRequest);
        setup.MapPost("/roster/import", ImportRoster);
        setup.MapGet("/thresholds", GetThresholds);
        setup.MapPut("/thresholds", SetThresholds);
    }

    private static async Task<Results<Ok<RosterImportReportDto>, BadRequest<RosterImportReportDto>, ProblemHttpResult>> ImportRoster(RosterImportRequestDto request,
        HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role != UserRole.HeadOfPerformance)
        {
            return Problem(StatusCodes.Status403Forbidden, "Not available for your role", "Only the Head of Performance imports the roster.");
        }
        var data = await cache.GetAsync(ct);
        var parse = RosterCsv.Parse(request.Csv ?? "", request.Mapping, data.Athletes, data.Squad.Id, data.Today);
        bool clean = parse.FileErrors.Count == 0 && parse.Rows.All(r => r.Issues.Count == 0);
        if (request.DryRun)
        {
            return TypedResults.Ok(Report(parse, imported: false));
        }
        if (!clean)
        {
            return TypedResults.BadRequest(Report(parse, imported: false)); // all or nothing: fix the rows, then import
        }
        var newAthletes = parse.Rows.Where(r => r.Athlete is not null).Select(r => r.Athlete!).ToList();
        db.Athletes.AddRange(newAthletes);
        db.AuditLogs.Add(new AuditLog
        {
            Actor = user.Actor, Role = user.Role.ToString(), Action = "Write", Entity = $"RosterImport:{newAthletes.Count}", TimestampUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(Report(parse, imported: true));
    }

    private static RosterImportReportDto Report(RosterParse parse, bool imported)
    {
        var rows = parse.Rows.Select(r => new RosterRowDto(r.RowNumber,
            r.Values.ToDictionary(v => v.Key.ToString(), v => v.Value),
            [.. r.Issues.Select(i => new RosterIssueDto(i.Field?.ToString(), i.Message))],
            r.Issues.Count > 0 ? "Error" : r.AlreadyInSquad ? "AlreadyInSquad" : imported ? "Imported" : "Ready")).ToList();
        return new RosterImportReportDto(parse.Headers,
            parse.Mapping.ToDictionary(m => m.Key.ToString(), m => m.Value),
            [.. Enum.GetValues<RosterField>().Select(f => new RosterFieldDto(f.ToString(), RosterCsv.Label(f), RosterCsv.Required.Contains(f)))],
            rows, rows.Count(r => r.Status is "Ready" or "Imported"), rows.Count(r => r.Status == "Error"), rows.Count(r => r.Status == "AlreadyInSquad"),
            imported, parse.FileErrors);
    }

    private static async Task<Results<Ok<ThresholdsDto>, ProblemHttpResult>> GetThresholds(HttpContext http, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role == UserRole.Athlete)
        {
            return Problem(StatusCodes.Status403Forbidden, "Not available for your role", "Thresholds are a staff setting.");
        }
        return TypedResults.Ok(Thresholds((await cache.GetAsync(ct)).Config, user.Role == UserRole.HeadOfPerformance));
    }

    /// <summary>Saves new values after checking the whole set with the engine's own rules (windows, orders, ranges).</summary>
    private static async Task<Results<Ok<ThresholdsDto>, ProblemHttpResult>> SetThresholds(ThresholdUpdateDto request, HttpContext http, RedlineDbContext db,
        SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role != UserRole.HeadOfPerformance)
        {
            return Problem(StatusCodes.Status403Forbidden, "Not available for your role", "Only the Head of Performance configures thresholds.");
        }
        var data = await cache.GetAsync(ct);
        var rows = await db.ThresholdConfigs.Where(t => t.SquadId == data.Squad.Id).ToListAsync(ct);
        var defaults = AnalyticsDefaults.All.ToDictionary(d => d.Key, d => d.Value);
        var overrides = rows.Where(r => defaults.ContainsKey(r.Key)).ToDictionary(r => r.Key, r => r.Value);
        foreach (var (key, value) in request.Values)
        {
            if (!defaults.ContainsKey(key))
            {
                return Problem(StatusCodes.Status400BadRequest, "Unknown threshold", $"There is no threshold '{key}'.");
            }
            if (IsWhole(key) && value != Math.Round(value))
            {
                return Problem(StatusCodes.Status400BadRequest, "Whole numbers only", $"{key} is a count or a number of days.");
            }
            overrides[key] = value;
        }
        AnalyticsConfig config;
        try
        {
            config = AnalyticsConfig.FromOverrides(overrides);
        }
        catch (ArgumentException e)
        {
            return Problem(StatusCodes.Status400BadRequest, "These thresholds don't fit together", e.Message);
        }
        foreach (var (key, value) in request.Values)
        {
            var row = rows.FirstOrDefault(r => r.Key == key);
            if (value == defaults[key])
            {
                if (row is not null) db.ThresholdConfigs.Remove(row);   // back to the default: no override
            }
            else if (row is null)
            {
                db.ThresholdConfigs.Add(new ThresholdConfig { SquadId = data.Squad.Id, Key = key, Value = value });
            }
            else
            {
                row.Value = value;
            }
            db.AuditLogs.Add(new AuditLog
            {
                Actor = user.Actor, Role = user.Role.ToString(), Action = "Write",
                Entity = $"Threshold:{key}={value.ToString(CultureInfo.InvariantCulture)}", TimestampUtc = DateTime.UtcNow,
            });
        }
        await db.SaveChangesAsync(ct);
        cache.Invalidate(); // every metric is recomputed with the new values
        return TypedResults.Ok(Thresholds(config, canEdit: true));
    }

    private static ThresholdsDto Thresholds(AnalyticsConfig config, bool canEdit)
    {
        var groups = AnalyticsDefaults.All
            .GroupBy(d => d.Key.Split('.')[0])
            .Select(g => new ThresholdGroupDto(g.Key, GroupTitles.GetValueOrDefault(g.Key, g.Key),
                [.. g.Select(d => new ThresholdDto(d.Key, d.Description, config.Get(d.Key), d.Value, IsWhole(d.Key), !NotAppliedYet.Contains(d.Key),
                    PulseOnly.Contains(d.Key) ? "applies to Match replay and to vest files you import from now on; sessions already saved keep their own threshold" : null))]))
            .ToList();
        return new ThresholdsDto(groups, canEdit);
    }

    private static bool IsWhole(string key) => WholeNumberWords.Any(w => key.Contains(w, StringComparison.Ordinal));

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
