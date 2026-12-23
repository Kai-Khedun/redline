using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Runs;

/// <summary>
/// Bring your own run: a GPX, TCX or vest CSV becomes a replay in the stadium. Anyone may preview one, and a preview is
/// never stored. A signed-in athlete can keep runs in their own app; only they can open them.
/// </summary>
public static class RunsEndpoints
{
    private const int MaxRunsPerAthlete = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapRunsApi(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/runs/preview", Preview).WithTags("Runs").ProducesProblem(StatusCodes.Status400BadRequest);
        var mine = app.MapGroup("/api/me/runs").WithTags("Runs").AddEndpointFilter<CurrentUserFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status400BadRequest);
        mine.MapGet("/", List);
        mine.MapPost("/", Save);
        mine.MapGet("/{runId:int}", Get);
        mine.MapDelete("/{runId:int}", Delete);
    }

    private static async Task<Results<Ok<RunDto>, ProblemHttpResult>> Preview(RunUploadDto request, SquadDataCache cache, CancellationToken ct) =>
        RunReader.Read(request, (await cache.GetAsync(ct)).Config, out string? problem) is { } run ? TypedResults.Ok(run) : Problem(StatusCodes.Status400BadRequest, "That file didn't work", problem!);

    private static async Task<Results<Ok<List<RunSummaryDto>>, ProblemHttpResult>> List(HttpContext http, RedlineDbContext db, CancellationToken ct) =>
        AthleteId(http) is not { } id ? NotAthlete() : TypedResults.Ok(await db.RecordedRuns.AsNoTracking().Where(r => r.AthleteId == id)
            .OrderByDescending(r => r.CreatedUtc).Select(r => new RunSummaryDto(r.Id, r.Name, r.RecordedOn, r.DistanceM, r.DurationS)).ToListAsync(ct));

    /// <summary>Keeps a run. It is performance data, so it needs the same consent as the club's GPS.</summary>
    private static async Task<Results<Ok<RunDto>, ProblemHttpResult>> Save(RunUploadDto request, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (AthleteId(http) is not { } id)
        {
            return NotAthlete();
        }
        var data = await cache.GetAsync(ct);
        if (!data.HasConsent(data.Find(id)!, ConsentType.GpsPerformance))
        {
            return Problem(StatusCodes.Status409Conflict, "Consent needed", "Keeping a run needs GPS & performance consent. You can switch it on in My privacy.");
        }
        if (await db.RecordedRuns.CountAsync(r => r.AthleteId == id, ct) >= MaxRunsPerAthlete)
        {
            return Problem(StatusCodes.Status409Conflict, "Your list is full", $"You can keep {MaxRunsPerAthlete} runs. Delete one first.");
        }
        if (RunReader.Read(request, data.Config, out string? problem) is not { } run)
        {
            return Problem(StatusCodes.Status400BadRequest, "That file didn't work", problem!);
        }
        var row = new RecordedRun
        {
            AthleteId = id, Name = run.Name, Source = run.Source, RecordedOn = run.RecordedOn, DistanceM = run.DistanceM, DurationS = run.DurationS,
            ResultJson = JsonSerializer.Serialize(run, Json), CreatedUtc = DateTime.UtcNow,
        };
        db.RecordedRuns.Add(row);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(run with { Id = row.Id });
    }

    private static async Task<Results<Ok<RunDto>, ProblemHttpResult>> Get(int runId, HttpContext http, RedlineDbContext db, CancellationToken ct)
    {
        if (AthleteId(http) is not { } id)
        {
            return NotAthlete();
        }
        var row = await db.RecordedRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId && r.AthleteId == id, ct);
        return row is null ? NoRun() : TypedResults.Ok(JsonSerializer.Deserialize<RunDto>(row.ResultJson, Json)! with { Id = row.Id });
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Delete(int runId, HttpContext http, RedlineDbContext db, CancellationToken ct)
    {
        if (AthleteId(http) is not { } id)
        {
            return NotAthlete();
        }
        return await db.RecordedRuns.Where(r => r.Id == runId && r.AthleteId == id).ExecuteDeleteAsync(ct) == 0 ? NoRun() : TypedResults.NoContent();
    }

    private static int? AthleteId(HttpContext http) => CurrentUserFilter.Current(http) is { Role: UserRole.Athlete, AthleteId: { } id } ? id : null;

    private static ProblemHttpResult NotAthlete() => Problem(StatusCodes.Status403Forbidden, "For athletes", "Runs are private to the athlete who recorded them.");

    private static ProblemHttpResult NoRun() => Problem(StatusCodes.Status404NotFound, "No such run", "That run isn't in your list.");

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
