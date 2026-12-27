using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics;
using Redline.Analytics.External;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Vests;

/// <summary>
/// Importing a squad's vest recordings after a session, for the Head of Performance. Files are read one at a time into
/// totals (preview), and only then saved in one go. Positions are never stored. A player who hasn't agreed to GPS data is left
/// out here, on the server, and every import can be undone.
/// </summary>
public static class VestsEndpoints
{
    /// <summary>Twenty players for two hours at ten rows a second.</summary>
    private const long MaxFileBytes = 150_000_000;
    private const string FileNameHeader = "X-File-Name";
    private const int SessionsShownDays = 28;
    private const int ImportsShown = 10;
    private const int DaysBetweenMatches = 7;

    public static void MapVestsApi(this IEndpointRouteBuilder app)
    {
        var vests = app.MapGroup("/api/vests").WithTags("Vest import").AddEndpointFilter<CurrentUserFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
        vests.MapGet("/", Desk);
        vests.MapGet("/example", Example).Produces<string>(contentType: "text/csv");
        vests.MapPost("/files", ReadFile).Accepts<string>("text/csv").WithMetadata(new RequestSizeLimitAttribute(MaxFileBytes));
        vests.MapGet("/files/{id}", Totals);
        vests.MapPost("/imports", Save);
        vests.MapDelete("/imports/{id:int}", Undo);
    }

    private static async Task<Results<Ok<VestDeskDto>, ProblemHttpResult>> Desk(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (!MayImport(http, out _, out var refusal))
        {
            return refusal;
        }
        var data = await cache.GetAsync(ct);
        var hasNumbers = data.Gps.ToLookup(g => g.SessionId, g => g.AthleteId);
        var hasMinutes = data.Participations.ToLookup(p => p.SessionId, p => p.AthleteId);
        var vests = await db.Devices.AsNoTracking().Where(d => d.Type == DeviceType.GpsVest && d.AthleteId != null).ToListAsync(ct);
        var imports = await db.VestImports.AsNoTracking().Include(i => i.Session).OrderByDescending(i => i.Id).Take(ImportsShown)
            .Select(i => new VestImportDto(i.Id, i.Session.Date, i.Session.Title, db.GpsSummaries.Count(g => g.VestImportId == i.Id), i.ImportedBy, i.ImportedUtc)).ToListAsync(ct);
        return TypedResults.Ok(new VestDeskDto(data.Today,
            [.. data.Sessions.Where(s => s.Type != SessionType.Rehab && s.Date <= data.Today && s.Date > data.Today.AddDays(-SessionsShownDays))
                .OrderByDescending(s => s.Date).Select(s => new VestSessionDto(s.Id, s.Date, s.Title, s.Type.ToString(), [.. hasNumbers[s.Id]], [.. hasMinutes[s.Id]]))],
            [.. data.Athletes.Select(a =>
            {
                bool consented = data.HasConsent(a, ConsentType.GpsPerformance);
                return new VestPlayerDto(a.Id, a.FullName, a.ShirtNumber, consented, data.AgreedToLiveTracking(a), vests.FirstOrDefault(v => v.AthleteId == a.Id)?.Serial, consented ? TestedTopKmh(data, a) : null);
            })],
            imports));
    }

    private static double? TestedTopKmh(SquadData data, Athlete athlete) =>
        data.BaselineTests.Where(b => b.AthleteId == athlete.Id && b.TestType == BaselineTestType.MaxSpeed && b.Value is not null).MaxBy(b => b.TestedOn)?.Value is { } topMs
            ? Math.Round(topMs * AnalyticsDefaults.KmhPerMs, 1) : null;

    /// <summary>
    /// A simulated file to try the import with: players from this squad and their vest numbers. The last recording has a vest
    /// number Redline doesn't know and no name, so staff see what choosing the player is like.
    /// </summary>
    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> Example(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        const int known = 7;
        if (!MayImport(http, out _, out var refusal))
        {
            return refusal;
        }
        var data = await cache.GetAsync(ct);
        var paired = await db.Devices.AsNoTracking().Where(d => d.Type == DeviceType.GpsVest && d.AthleteId != null).OrderBy(d => d.Serial).ToListAsync(ct);
        var vests = paired.Select(d => (d.Serial, Athlete: data.Find(d.AthleteId!.Value))).Where(v => v.Athlete is { Status: AvailabilityStatus.Available, Position: not Position.GK }).Take(known) // the simulator only knows outfield running
            .Select(v => (v.Serial, v.Athlete!.FullName)).Append(("NEW-VEST", "")).ToList();
        return TypedResults.Content(ExampleFile.Write(vests, losesSignal: 2), "text/csv");
    }

    /// <summary>Reads one file (the request's body) into a row per recording. Saves nothing.</summary>
    private static async Task<Results<Ok<IReadOnlyList<VestRowDto>>, ProblemHttpResult>> ReadFile(HttpContext http, RedlineDbContext db, SquadDataCache cache, PendingVests pending, CancellationToken ct)
    {
        if (!MayImport(http, out var user, out var refusal))
        {
            return refusal;
        }
        string fileName = Uri.UnescapeDataString(http.Request.Headers[FileNameHeader].ToString());
        var data = await cache.GetAsync(ct);
        var vests = await db.Devices.AsNoTracking().Where(d => d.Type == DeviceType.GpsVest).ToListAsync(ct);
        IReadOnlyList<VestRecording> recordings;
        try
        {
            using var reader = new StreamReader(http.Request.Body);
            recordings = await VestFileReader.ReadAsync(reader, ct);
        }
        catch (RunFileException e)
        {
            return Problem(StatusCodes.Status400BadRequest, "This file can't be read", e.Message);
        }
        if (recordings.Count == 0)
        {
            return Problem(StatusCodes.Status400BadRequest, "This file can't be read", "There are no positions in it. Was the vest switched on outside?");
        }
        return TypedResults.Ok<IReadOnlyList<VestRowDto>>([.. recordings.Select(recording =>
        {
            var (athlete, matchedBy) = VestMatcher.Find(recording.Device, recording.PlayerName, fileName, data.Athletes, vests);
            VestRowDto Row(string id, VestTotals? totals, string? problem) => new(id, fileName, recording.Device, recording.PlayerName, recording.StartedUtc,
                athlete?.Id, matchedBy, totals is null ? null : ToDto(totals), problem, recording.Simulated);
            if (athlete is not null && !data.HasConsent(athlete, ConsentType.GpsPerformance))
            {
                return Row("", null, NoConsent(athlete)); // not worked out at all, so there is nothing to see
            }
            var totals = VestReading.Totals(recording.Fixes, data.Config, out string? problem);
            string? id = totals is null ? "" : pending.Add(user.Actor, recording.Device, totals, recording.Simulated);
            return id is null ? Row("", null, "Too many recordings are waiting to be saved. Save those first.")
                : Row(id, athlete is null ? null : totals, problem); // it may belong to somebody who said no, so nothing is shown until staff say whose it is
        })]);
    }

    /// <summary>What a recording measured, once staff have said whose it is and that player agreed to GPS data.</summary>
    private static async Task<Results<Ok<VestTotalsDto>, ProblemHttpResult>> Totals(string id, int athleteId, HttpContext http, SquadDataCache cache, PendingVests pending, CancellationToken ct)
    {
        if (!MayImport(http, out var user, out var refusal))
        {
            return refusal;
        }
        var data = await cache.GetAsync(ct);
        if (pending.Find(user.Actor, id) is not { } recording || data.Find(athleteId) is not { } athlete)
        {
            return TooLate();
        }
        return data.HasConsent(athlete, ConsentType.GpsPerformance) ? TypedResults.Ok(ToDto(recording.Totals)) : Problem(StatusCodes.Status409Conflict, "Consent needed", NoConsent(athlete));
    }

    /// <summary>Saves the chosen recordings into one session, all or none.</summary>
    private static async Task<Results<Ok<VestSavedDto>, ProblemHttpResult>> Save(VestSaveDto request, HttpContext http, RedlineDbContext db, SquadDataCache cache, PendingVests pending, CancellationToken ct)
    {
        if (!MayImport(http, out var user, out var refusal))
        {
            return refusal;
        }
        var data = await cache.GetAsync(ct);
        var chosen = new List<Chosen>();
        foreach (var row in request.Rows ?? [])
        {
            if (pending.Find(user.Actor, row.Id) is not { } recording || data.Find(row.AthleteId) is not { } athlete)
            {
                return TooLate();
            }
            if (!data.HasConsent(athlete, ConsentType.GpsPerformance))
            {
                return Problem(StatusCodes.Status409Conflict, "Consent needed", NoConsent(athlete));
            }
            if (chosen.Any(c => c.Athlete.Id == athlete.Id))
            {
                return Problem(StatusCodes.Status400BadRequest, "One recording per player", $"{athlete.FullName} has two recordings. Leave one out.");
            }
            chosen.Add(new Chosen(athlete, recording, row.Minutes));
        }
        if (chosen.Count == 0)
        {
            return Problem(StatusCodes.Status400BadRequest, "Nothing to save", "Choose at least one recording.");
        }
        int simulated = chosen.Count(c => c.Recording.Simulated);
        if (simulated > 0 && (request.SessionId is not null || simulated < chosen.Count))
        {
            return Problem(StatusCodes.Status400BadRequest, "Keep simulated recordings apart", "They can only go into a new session of their own, which is labelled as simulated.");
        }

        Session? session;
        if (request.SessionId is { } sessionId)
        {
            session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.SquadId == data.Squad.Id && s.Date <= data.Today, ct);
            if (session is null)
            {
                return Problem(StatusCodes.Status404NotFound, "Session not found", "Choose the session again.");
            }
        }
        else if ((session = NewSession(request.NewSession, chosen, data)) is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "Choose a session", $"A new session needs a type and a day, no later than {data.Today:d MMMM yyyy}.");
        }
        int id = session.Id; // 0 for a new one: nobody has numbers for it yet
        var taken = await db.GpsSummaries.Where(g => g.SessionId == id).Select(g => g.AthleteId).ToListAsync(ct);
        if (chosen.Where(c => taken.Contains(c.Athlete.Id)).Select(c => c.Athlete.FullName).ToList() is { Count: > 0 } already)
        {
            return Problem(StatusCodes.Status409Conflict, "Already has numbers", $"{string.Join(", ", already)} already {(already.Count == 1 ? "has" : "have")} GPS numbers for this session. Undo that import first, or leave them out.");
        }

        var knownMinutes = await db.SessionParticipations.Where(p => p.SessionId == id).Select(p => p.AthleteId).ToListAsync(ct);
        if (chosen.FirstOrDefault(c => !knownMinutes.Contains(c.Athlete.Id) && c.Minutes is null or < 1 or > (int)VestReading.LongestMin) is { } unknown)
        {
            return Problem(StatusCodes.Status400BadRequest, "Minutes needed", $"How many minutes did {unknown.Athlete.FullName} {(session.Type == SessionType.Match ? "play" : "train")}? The vest can't tell: it may have been on for longer.");
        }

        var import = new VestImport { Session = session, CreatedSession = request.SessionId is null, ImportedBy = user.Actor, ImportedUtc = DateTime.UtcNow };
        db.VestImports.Add(import);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct); // gives the import its number, which every row it adds carries
        foreach (var (athlete, recording, minutes) in chosen)
        {
            if (!knownMinutes.Contains(athlete.Id))
            {
                // Their rating isn't known yet, so it stays empty: missing, not zero.
                db.SessionParticipations.Add(new SessionParticipation { SessionId = session.Id, AthleteId = athlete.Id, DurationMin = minutes!.Value, VestImportId = import.Id });
            }
            db.GpsSummaries.Add(ToSummary(recording.Totals, session.Id, athlete.Id, import.Id, data.Config));
            db.AuditLogs.Add(Audit(user, "Write", import.Id, athlete.Id));
        }
        if (request.RememberVests)
        {
            await PairAsync(db, chosen, ct);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Problem(StatusCodes.Status409Conflict, "Someone else just saved this session", "Open the page again to see what is there now.");
        }
        await transaction.CommitAsync(ct);
        pending.Remove(chosen.Select(c => c.Recording.Id));
        cache.Invalidate();
        return TypedResults.Ok(new VestSavedDto(import.Id, chosen.Count, session.Date, session.Title));
    }

    /// <summary>Takes out what an import added. A session or a player's part in it stays if something else has been added to it since.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> Undo(int id, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (!MayImport(http, out var user, out var refusal))
        {
            return refusal;
        }
        var import = await db.VestImports.Include(i => i.Session).FirstOrDefaultAsync(i => i.Id == id, ct);
        if (import is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Import not found", "It has already been undone.");
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.AuditLogs.AddRange((await db.GpsSummaries.Where(g => g.VestImportId == id).Select(g => g.AthleteId).ToListAsync(ct)).Select(athleteId => Audit(user, "Delete", id, athleteId)));
        await db.GpsSummaries.Where(g => g.VestImportId == id).ExecuteDeleteAsync(ct);
        await db.SessionParticipations.Where(p => p.VestImportId == id && p.Rpe == null).ExecuteDeleteAsync(ct); // a player's own rating is never thrown away
        bool sessionIsEmpty = !await db.SessionParticipations.AnyAsync(p => p.SessionId == import.SessionId, ct) && !await db.GpsSummaries.AnyAsync(g => g.SessionId == import.SessionId, ct);
        db.VestImports.Remove(import);
        if (import.CreatedSession && sessionIsEmpty)
        {
            db.Sessions.Remove(import.Session);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        cache.Invalidate();
        return TypedResults.NoContent();
    }

    private static Session? NewSession(VestNewSessionDto? wanted, List<Chosen> chosen, SquadData data)
    {
        if (wanted is null || wanted.Date > data.Today || wanted.Date <= data.Today.AddDays(-SessionsShownDays)
            || !Enum.TryParse<SessionType>(wanted.Type, out var type) || type is not (SessionType.Training or SessionType.Match or SessionType.Recovery))
        {
            return null;
        }
        return new Session
        {
            SquadId = data.Squad.Id, Date = wanted.Date, Type = type, Title = $"{type} ({(chosen.Any(c => c.Recording.Simulated) ? "simulated" : "from")} vests)", MatchDayCode = MatchDay(wanted.Date, type, data),
            PlannedDurationMin = chosen.Max(c => c.Minutes ?? Minutes(c.Recording.Totals)),
        };
    }

    /// <summary>Where a day falls in the week: just after the last match, or so many days before the next one (a week later when it isn't known yet, as in the planner).</summary>
    private static MatchDayCode MatchDay(DateOnly date, SessionType type, SquadData data)
    {
        var matches = data.Sessions.Where(s => s.Type == SessionType.Match).Select(s => s.Date).ToList();
        if (type == SessionType.Match || matches.Contains(date))
        {
            return MatchDayCode.MD;
        }
        var last = matches.Where(d => d < date).DefaultIfEmpty(date.AddDays(-DaysBetweenMatches)).Max();
        var next = matches.Where(d => d > date).DefaultIfEmpty(last.AddDays(DaysBetweenMatches)).Min();
        return (date.DayNumber - last.DayNumber, next.DayNumber - date.DayNumber) switch
        {
            (1, _) => MatchDayCode.MDPlus1,
            (_, 1) => MatchDayCode.MDMinus1,
            (2, > 4) => MatchDayCode.MDPlus2,
            (_, 2) => MatchDayCode.MDMinus2,
            (_, 3) => MatchDayCode.MDMinus3,
            _ => MatchDayCode.MDMinus4,
        };
    }

    /// <summary>Pairs each vest with the player who wore it. A player has one vest: an old one becomes free.</summary>
    private static async Task PairAsync(RedlineDbContext db, List<Chosen> chosen, CancellationToken ct)
    {
        const int longestSerial = 32;
        var vests = await db.Devices.Where(d => d.Type == DeviceType.GpsVest).ToListAsync(ct);
        foreach (var (athlete, recording, _) in chosen.Where(c => c.Recording.Vest is { Length: <= longestSerial }))
        {
            string serial = recording.Vest!.ToUpperInvariant();
            var vest = vests.FirstOrDefault(d => d.Serial == serial);
            if (vest?.AthleteId == athlete.Id)
            {
                continue;
            }
            foreach (var old in vests.Where(d => d.AthleteId == athlete.Id))
            {
                (old.AthleteId, old.PairedUtc) = (null, null);
            }
            if (vest is null)
            {
                vest = new Device { Serial = serial, Type = DeviceType.GpsVest };
                vests.Add(vest);
                db.Devices.Add(vest);
            }
            (vest.AthleteId, vest.PairedUtc) = (athlete.Id, DateTime.UtcNow);
        }
    }

    private static GpsSummary ToSummary(VestTotals totals, int sessionId, int athleteId, int importId, AnalyticsConfig config)
    {
        double distance = Math.Round(totals.Load.TotalDistanceM, 1), sprint = Math.Round(totals.Load.SprintDistanceM, 1);
        return new GpsSummary
        {
            SessionId = sessionId, AthleteId = athleteId, VestImportId = importId,
            TotalDistanceM = distance, SprintDistanceM = sprint, HsrDistanceM = Math.Min(Math.Round(totals.Load.HsrDistanceM, 1), Math.Round(distance - sprint, 1)),
            Accels = totals.Load.Accels, Decels = totals.Load.Decels, MaxSpeedMs = Math.Round(totals.TopSpeedMs, 2),
            PlayerLoad = null, // measured by the vest's own motion sensor; never worked out from positions
            SampleRateHz = Math.Round(totals.Load.SampleRateHz, 1),
            MinEffortDurationS = config.HsrMinDwellS, SprintMinEffortDurationS = config.SprintMinDwellS, AccelMinDurationS = config.AccelMinDurationS,
            HsrThresholdMs = config.HsrThresholdMs, SprintThresholdMs = config.SprintThresholdMs, AccelThresholdMs2 = config.AccelThresholdMs2, DecelThresholdMs2 = config.DecelThresholdMs2,
            DataQuality = totals.Coverage.Grade switch { RecordingGrade.Good => DataQuality.Good, RecordingGrade.Fair => DataQuality.Fair, _ => DataQuality.Poor },
        };
    }

    private static VestTotalsDto ToDto(VestTotals t) => new(Minutes(t), (int)Math.Round(t.Coverage.BreakMin), (int)Math.Round(t.Load.TotalDistanceM), (int)Math.Round(t.Load.HsrDistanceM), (int)Math.Round(t.Load.SprintDistanceM),
        t.Load.SprintEfforts, Math.Round(t.TopSpeedMs * AnalyticsDefaults.KmhPerMs, 1), t.Load.Accels, t.Load.Decels, Math.Round(t.Load.SampleRateHz, 1), t.Coverage.Grade.ToString(), Math.Round(t.Coverage.LostShare * 100, 1));

    private static int Minutes(VestTotals totals) => Math.Max(1, (int)Math.Round(totals.Coverage.SessionMin));

    /// <summary>One recording staff chose to save.</summary>
    private sealed record Chosen(Athlete Athlete, PendingVest Recording, int? Minutes);

    private static AuditLog Audit(CurrentUser user, string action, int importId, int athleteId) =>
        new() { Actor = user.Actor, Role = user.Role.ToString(), Action = action, Entity = $"VestImport:{importId}", EntityId = athleteId.ToString(CultureInfo.InvariantCulture), TimestampUtc = DateTime.UtcNow };

    private static ProblemHttpResult TooLate() =>
        Problem(StatusCodes.Status409Conflict, "Choose the files again", "These recordings were read more than half an hour ago, so they are gone.");

    private static string NoConsent(Athlete athlete) => $"{athlete.FullName} hasn't agreed to GPS data, so this recording is left out.";

    private static bool MayImport(HttpContext http, out CurrentUser user, out ProblemHttpResult refusal)
    {
        user = CurrentUserFilter.Current(http);
        refusal = Problem(StatusCodes.Status403Forbidden, "Not available for your role", "Only the Head of Performance imports vest recordings.");
        return user.Role == UserRole.HeadOfPerformance;
    }

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
