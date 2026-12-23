using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Runs;

/// <summary>
/// Bring your own run: a GPX, TCX or vest CSV becomes a replay in the stadium. Anyone may preview one, and a preview is
/// never stored. A signed-in athlete can keep runs in their own app; only they can open them.
/// </summary>
public static class RunsEndpoints
{
    private const int MaxFileCharacters = 10_000_000;
    private const int MaxRunsPerAthlete = 50;
    private const int MaxPathPoints = 5000;
    private const int MaxNameLength = 60;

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
        Read(request, (await cache.GetAsync(ct)).Config, out string? problem) is { } run ? TypedResults.Ok(run) : Problem(StatusCodes.Status400BadRequest, "That file didn't work", problem!);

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
        if (Read(request, data.Config, out string? problem) is not { } run)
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

    private static RunDto? Read(RunUploadDto request, AnalyticsConfig config, out string? problem)
    {
        problem = null;
        if (string.IsNullOrEmpty(request.Content) || request.Content.Length > MaxFileCharacters)
        {
            problem = "The file is empty or larger than 10 MB.";
            return null;
        }
        try
        {
            string fileName = request.FileName ?? "";
            var file = RunFileReader.Read(fileName, request.Content);
            // From here on there are only metres from the first point: where in the world it was is gone.
            var origin = file.Fixes[0];
            var fixes = file.Fixes.Select(f =>
            {
                var (x, y) = GpsRun.ToMetres(origin.LatitudeDeg, origin.LongitudeDeg, f.LatitudeDeg, f.LongitudeDeg);
                return new LocalFix(f.TimeS, x, y, f.AccuracyM);
            }).ToList();
            var run = GpsRun.FromFixes(fixes);
            if (run.Path.Count < 2)
            {
                problem = "There weren't enough usable positions in that recording.";
                return null;
            }
            string name = string.IsNullOrWhiteSpace(request.Name) ? Path.GetFileNameWithoutExtension(fileName) : request.Name;
            name = string.IsNullOrWhiteSpace(name) ? "My run" : name.Trim();
            return ToDto(run, name.Length > MaxNameLength ? name[..MaxNameLength] : name, file, config);
        }
        catch (RunFileException e)
        {
            problem = e.Message;
            return null;
        }
    }

    private static RunDto ToDto(GpsRunResult run, string name, RunFile file, AnalyticsConfig config)
    {
        // Fast recordings (a vest) go through the same engine as the match replay for distance, high-speed running and
        // sprints. It smooths positions itself, so it gets the cleaned fixes, never the smoothed path: twice would hide sprints.
        var load = run.SprintsAreReliable
            ? ExternalLoad.FromPositions([.. run.Cleaned.Select(p => new PositionSample(p.TimeS, p.X, p.Y))], run.SampleRateHz, config)
            : null;
        int every = Math.Max(1, (int)Math.Ceiling(run.Path.Count / (double)MaxPathPoints));
        var points = run.Path.Where((p, i) => i % every == 0 || p.StartsSegment || i == run.Path.Count - 1).ToList();
        string note = run.SprintsAreReliable
            ? string.Create(CultureInfo.InvariantCulture, $"Recorded {run.SampleRateHz:0} times a second, like a club's vest, so sprints can be measured.")
            : "Recorded too slowly to measure single sprints, so none are shown. Distance is good on a steady run in the open, and reads low with lots of tight turns. Short bursts read a little slow.";
        return new RunDto(null, name, file.Source, file.StartedOn, Math.Round(run.DurationS), Math.Round(run.MovingS), Math.Round(load?.TotalDistanceM ?? run.DistanceM),
            run.FastestMs is { } f ? Math.Round(f * AnalyticsDefaults.KmhPerMs, 1) : null, run.FastestStartS, Math.Round(run.SampleRateHz, 1),
            run.MedianAccuracyM is { } a ? Math.Round(a, 1) : null, run.SprintsAreReliable, load is null ? null : Math.Round(load.HsrDistanceM), load?.SprintEfforts, run.DroppedFixes, note,
            new RunPathDto([.. points.Select(p => Math.Round(p.TimeS, 1))], [.. points.Select(p => Math.Round(p.X, 1))], [.. points.Select(p => Math.Round(p.Y, 1))],
                [.. points.Select(p => Math.Round(p.SpeedMs * AnalyticsDefaults.KmhPerMs, 1))], [.. points.Select((p, i) => (p, i)).Where(q => q.p.StartsSegment).Select(q => q.i)]));
    }

    private static int? AthleteId(HttpContext http) => CurrentUserFilter.Current(http) is { Role: UserRole.Athlete, AthleteId: { } id } ? id : null;

    private static ProblemHttpResult NotAthlete() => Problem(StatusCodes.Status403Forbidden, "For athletes", "Runs are private to the athlete who recorded them.");

    private static ProblemHttpResult NoRun() => Problem(StatusCodes.Status404NotFound, "No such run", "That run isn't in your list.");

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
