using Microsoft.AspNetCore.Http.HttpResults;
using Redline.Analytics.Explain;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Api.Views;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Endpoints;

/// <summary>The main API surface (brief §8). Every athlete endpoint checks the caller's role on the server.</summary>
public static class RedlineEndpoints
{
    private const int DefaultRangeDays = 56;

    public static void MapRedlineApi(this IEndpointRouteBuilder app)
    {
        // Public: the header, the "Demo data" badge and the footer credits (also on the sign-in page). No athlete data.
        app.MapGet("/api/meta", GetMeta).WithTags("Meta");

        var api = app.MapGroup("/api").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status400BadRequest);
        api.MapGet("/metrics", () => TypedResults.Ok(MetricCatalog.All.Select(m => new MetricInfoDto(m.Key, m.Name, m.Formula, m.Citation, m.WhatItDoesNotMean)).ToList()))
            .WithTags("Meta");
        api.MapGet("/squad/overview", GetOverview).WithTags("Squad");

        var athletes = api.MapGroup("/athletes/{id:int}").WithTags("Athletes");
        athletes.MapGet("/summary", GetSummary);
        athletes.MapGet("/lines", GetLines);
        athletes.MapGet("/load", GetLoad);
        athletes.MapGet("/wellness", GetWellness);
        athletes.MapGet("/hrv", GetHrv);
        athletes.MapGet("/cmj", GetCmj);
        athletes.MapGet("/medical", GetMedical);
        athletes.MapGet("/growth", GetGrowth);
    }

    private static async Task<Ok<MetaDto>> GetMeta(SquadDataCache cache, CancellationToken ct)
    {
        var data = await cache.GetAsync(ct);
        return TypedResults.Ok(new MetaDto(
            data.Club.Name, data.Squad.Name, data.Squad.Season, data.Today, data.SeedRun.FirstDate, data.SeedRun.IsSynthetic,
            data.SeedRun.GeneratorVersion,
            ["All athletes are fictional and all season data is synthetic (Durban Breakers FC is not a real club).",
             "The landing page and Match replay use open tracking data with fictional player names: SkillCorner open data (MIT licence). Metrica Sports sample data (acknowledgement requested) can be imported the same way."],
            "Demo deployment: data is stored where this demo is hosted. A production deployment outside South Africa needs a POPIA s72 cross-border transfer basis."));
    }

    private static async Task<Results<Ok<SquadOverviewDto>, ProblemHttpResult>> GetOverview(HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (!user.CanReadSquad)
        {
            return Forbidden("Athletes can only see their own data.");
        }
        var overview = SquadOverview.Build(await cache.GetAsync(ct), user);
        // The squad view shows health-derived detail (wellness z, HRV SWC, RTP stage) to full-detail roles: log the read.
        if (user.Role is UserRole.HeadOfPerformance or UserRole.Physio)
        {
            Audit(db, user, "Read", "SquadReadiness", null);
            // Four weeks of one player's health data come along for some of the flagged players: those reads are logged by name.
            foreach (var item in overview.Brief.Items.Where(i => i.Line?.Key is "mornings" or "heart"))
            {
                Audit(db, user, "Read", "UsualLines", item.AthleteId);
            }
            await db.SaveChangesAsync(ct);
        }
        return TypedResults.Ok(overview);
    }

    private static Task<Results<Ok<AthleteSummaryDto>, ProblemHttpResult>> GetSummary(int id, HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.Athlete, (data, a, user) =>
        {
            if (user.CanReadHealthDetail(a.Id))
            {
                Audit(db, user, "Read", "ReadinessSummary", a.Id);
            }
            return AthleteViews.Summary(data, a, user);
        }, db);

    private static Task<Results<Ok<UsualLinesDto>, ProblemHttpResult>> GetLines(int id, HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.Athlete, (data, a, user) =>
        {
            if (user.CanReadHealthDetail(a.Id))
            {
                Audit(db, user, "Read", "UsualLines", a.Id);
            }
            return UsualLines.Build(data, a, user);
        }, db);

    private static Task<Results<Ok<LoadViewDto>, ProblemHttpResult>> GetLoad(int id, DateOnly? from, DateOnly? to, HttpContext http, SquadDataCache cache, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.Athlete, (data, a, user) =>
        {
            var (start, end) = Range(data, from, to);
            return AthleteViews.Load(data, a, start, end, user.CanReadHealthDetail(a.Id));
        });

    private static Task<Results<Ok<WellnessViewDto>, ProblemHttpResult>> GetWellness(int id, DateOnly? from, DateOnly? to, HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.HealthDetail, (data, a, user) =>
        {
            var (start, end) = Range(data, from, to);
            Audit(db, user, "Read", "WellnessEntry", a.Id);
            return AthleteViews.Wellness(data, a, start, end);
        }, db);

    private static Task<Results<Ok<HrvViewDto>, ProblemHttpResult>> GetHrv(int id, DateOnly? from, DateOnly? to, HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.HealthDetail, (data, a, user) =>
        {
            var (start, end) = Range(data, from, to);
            Audit(db, user, "Read", "HrvReading", a.Id);
            return AthleteViews.Hrv(data, a, start, end);
        }, db);

    private static Task<Results<Ok<CmjViewDto>, ProblemHttpResult>> GetCmj(int id, HttpContext http, SquadDataCache cache, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.Athlete, (data, a, user) => AthleteViews.Cmj(data, a, user.CanReadHealthDetail(a.Id)));

    private static Task<Results<Ok<MedicalViewDto>, ProblemHttpResult>> GetMedical(int id, HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.Medical, (data, a, user) =>
        {
            Audit(db, user, "Read", "Injury", a.Id);
            return AthleteViews.Medical(data, a, user);
        }, db);

    private static Task<Results<Ok<GrowthViewDto>, ProblemHttpResult>> GetGrowth(int id, HttpContext http, SquadDataCache cache, RedlineDbContext db, CancellationToken ct) =>
        WithAthlete(id, http, cache, ct, Access.HealthDetail, (data, a, user) =>
        {
            Audit(db, user, "Read", "GrowthMeasurement", a.Id);
            return AthleteViews.Growth(data, a);
        }, db);

    // ------------------------------------------------------------ helpers

    private enum Access { Athlete, HealthDetail, Medical }

    /// <summary>Loads the athlete, enforces the role rule, builds the view and writes any audit rows.</summary>
    private static async Task<Results<Ok<T>, ProblemHttpResult>> WithAthlete<T>(
        int id, HttpContext http, SquadDataCache cache, CancellationToken ct, Access access,
        Func<SquadData, Athlete, CurrentUser, T> build, RedlineDbContext? db = null)
    {
        var user = CurrentUserFilter.Current(http);
        var data = await cache.GetAsync(ct);
        var athlete = data.Find(id);
        if (athlete is null)
        {
            return TypedResults.Problem($"No athlete with id {id}.", statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }
        bool allowed = access switch
        {
            Access.HealthDetail => user.CanReadHealthDetail(id),
            Access.Medical => user.CanReadMedical(id),
            _ => user.CanReadAthlete(id),
        };
        if (!allowed)
        {
            return Forbidden(access == Access.Athlete
                ? "Athletes can only see their own data."
                : "Your role can see the readiness status, not this health data.");
        }
        var view = build(data, athlete, user);
        if (db is not null)
        {
            await db.SaveChangesAsync(ct);
        }
        return TypedResults.Ok(view);
    }

    private static ProblemHttpResult Forbidden(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");

    /// <summary>Every read of health or medical data is logged (POPIA s19 safeguards; brief §14.4).</summary>
    private static void Audit(RedlineDbContext db, CurrentUser user, string action, string entity, int? athleteId) =>
        db.AuditLogs.Add(new AuditLog
        {
            Actor = user.Actor,
            Role = user.Role.ToString(),
            Action = action,
            Entity = entity,
            EntityId = athleteId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            TimestampUtc = DateTime.UtcNow,
        });

    /// <summary>Default range: the last 8 weeks up to the demo's "today". Clamped to the data.</summary>
    private static (DateOnly From, DateOnly To) Range(SquadData data, DateOnly? from, DateOnly? to)
    {
        DateOnly end = to is { } t && t < data.Today ? t : data.Today;
        DateOnly start = from ?? end.AddDays(-(DefaultRangeDays - 1));
        if (start < data.SeedRun.FirstDate)
        {
            start = data.SeedRun.FirstDate;
        }
        return start > end ? (end, end) : (start, end);
    }
}
