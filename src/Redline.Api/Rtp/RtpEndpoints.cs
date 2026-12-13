using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics.Rtp;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Rtp;

/// <summary>
/// The return-to-play board (brief §4.7, §8): for the Physio and the Head of Performance only. Live criteria values come
/// from <see cref="RtpCriteria"/>, always against the athlete's own pre-injury values. The medical team moves cases;
/// "return to performance" happens only when both the physio and the head of performance have signed off. Nothing
/// moves a player on automatically. Every read and write is audited.
/// </summary>
public static class RtpEndpoints
{
    /// <summary>Cases that reached "return to performance" stay on the board this long (days), then drop off.</summary>
    private const int ClosedCasesShownDays = 60;

    /// <summary>A criterion target must be a sensible % of the athlete's own reference.</summary>
    private const double MinTargetPct = 50, MaxTargetPct = 120;

    /// <summary>The chronic-load curve starts this many days before the injury, so the pre-injury level is visible.</summary>
    private const int CurveDaysBeforeInjury = 14;

    private static readonly RtpStageDto[] Stages =
    [
        new(nameof(RtpStage.Injured), "Injured", "Diagnosis and protection."),
        new(nameof(RtpStage.RehabControl), "Rehab (control)", "Restoring capacity; running in a controlled setting."),
        new(nameof(RtpStage.ReturnToParticipation), "Return to participation", "Modified training with the team."),
        new(nameof(RtpStage.ReturnToSport), "Return to sport", "Full training, not yet match-fit."),
        new(nameof(RtpStage.ReturnToPerformance), "Return to performance", "Match-fit. Needs both sign-offs: physio and head of performance."),
    ];

    private const string CriteriaNote =
        "Staff-set criteria, each against the player's own pre-injury values. They inform a shared decision; they never move a player on by themselves.";

    public static void MapRtpApi(this IEndpointRouteBuilder app)
    {
        var rtp = app.MapGroup("/api/rtp").WithTags("Return to play").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status400BadRequest);
        rtp.MapGet("/", GetBoard);
        rtp.MapPatch("/{caseId:int}/stage", ChangeStage);
        rtp.MapPost("/{caseId:int}/sign-off", SignOff);
        rtp.MapPut("/{caseId:int}/criteria/{criterionId:int}", SetTarget);
    }

    private static async Task<Results<Ok<RtpBoardDto>, ProblemHttpResult>> GetBoard(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role is not (UserRole.Physio or UserRole.HeadOfPerformance))
        {
            return Forbidden();
        }
        var board = Board(await cache.GetAsync(ct), user);
        // Every athlete whose medical detail is on screen gets their own audit row (POPIA s32: "who viewed my data?").
        foreach (var card in board.Cases.Where(c => c.DataAvailability == "Available"))
        {
            Audit(db, user, "Read", user.CanReadMedicalNotes(card.AthleteId) ? "RtpCase+Notes" : "RtpCase", card.AthleteId);
        }
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(board);
    }

    /// <summary>The medical team moves a case between stages; a setback is always allowed. Sign-offs reset on every move.</summary>
    private static async Task<Results<Ok<RtpBoardDto>, ProblemHttpResult>> ChangeStage(int caseId, RtpStageChangeDto request, HttpContext http, RedlineDbContext db,
        SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role != UserRole.Physio)
        {
            return Problem(StatusCodes.Status403Forbidden, "Medical staff only", "Only the medical team moves cases on the return-to-play board.");
        }
        if (!Enum.TryParse<RtpStage>(request.Stage, true, out var stage) || !Enum.IsDefined(stage) || int.TryParse(request.Stage, out _))
        {
            return Problem(StatusCodes.Status400BadRequest, "Unknown stage", $"Stages: {string.Join(", ", Enum.GetNames<RtpStage>())}.");
        }
        var rtpCase = await db.RtpCases.Include(c => c.Injury).ThenInclude(i => i.Athlete).FirstOrDefaultAsync(c => c.Id == caseId, ct);
        if (rtpCase is null)
        {
            return Problem(StatusCodes.Status404NotFound, "No such case", $"No return-to-play case {caseId}.");
        }
        if (rtpCase.Injury.ReturnedOn is not null)
        {
            return Problem(StatusCodes.Status409Conflict, "Case closed", "This player has returned to performance. A new injury opens a new case.");
        }
        if (stage == RtpStage.ReturnToPerformance)
        {
            return Problem(StatusCodes.Status409Conflict, "Needs both sign-offs",
                "Return to performance is a shared decision: the physio and the head of performance each sign off, and the case moves when both have.");
        }
        if (stage == rtpCase.Stage)
        {
            return Problem(StatusCodes.Status400BadRequest, "Already there", $"The case is already in {stage}.");
        }
        var data = await cache.GetAsync(ct);
        rtpCase.Stage = stage;
        rtpCase.StageEnteredOn = data.Today;
        (rtpCase.PhysioSignOffBy, rtpCase.PhysioSignOffUtc, rtpCase.PerformanceSignOffBy, rtpCase.PerformanceSignOffUtc) = (null, null, null, null);
        rtpCase.Injury.Athlete.Status = stage is RtpStage.Injured or RtpStage.RehabControl ? AvailabilityStatus.Unavailable : AvailabilityStatus.Modified;
        Audit(db, user, "Write", $"RtpStage:{stage}", rtpCase.Injury.AthleteId);
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(Board(await cache.GetAsync(ct), user));
    }

    /// <summary>
    /// The physio or the head of performance signs off "return to performance" for a case in "return to sport". When
    /// both have signed, the case moves on and the player is available again: two people decided, nothing automatic.
    /// </summary>
    private static async Task<Results<Ok<RtpBoardDto>, ProblemHttpResult>> SignOff(int caseId, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role is not (UserRole.Physio or UserRole.HeadOfPerformance))
        {
            return Forbidden();
        }
        var rtpCase = await db.RtpCases.Include(c => c.Injury).ThenInclude(i => i.Athlete).FirstOrDefaultAsync(c => c.Id == caseId, ct);
        if (rtpCase is null)
        {
            return Problem(StatusCodes.Status404NotFound, "No such case", $"No return-to-play case {caseId}.");
        }
        if (rtpCase.Stage != RtpStage.ReturnToSport || rtpCase.Injury.ReturnedOn is not null)
        {
            return Problem(StatusCodes.Status409Conflict, "Not ready for sign-off", "Sign-off is for a player in return to sport (full training).");
        }
        var now = DateTime.UtcNow;
        if (user.Role == UserRole.Physio)
        {
            (rtpCase.PhysioSignOffBy, rtpCase.PhysioSignOffUtc) = (user.Actor, now);
        }
        else
        {
            (rtpCase.PerformanceSignOffBy, rtpCase.PerformanceSignOffUtc) = (user.Actor, now);
        }
        var data = await cache.GetAsync(ct);
        if (rtpCase.PhysioSignOffUtc is not null && rtpCase.PerformanceSignOffUtc is not null)
        {
            rtpCase.Stage = RtpStage.ReturnToPerformance;
            rtpCase.StageEnteredOn = data.Today;
            rtpCase.Injury.ReturnedOn = data.Today;
            rtpCase.Injury.Athlete.Status = AvailabilityStatus.Available;
        }
        Audit(db, user, "Write", "RtpSignOff", rtpCase.Injury.AthleteId);
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(Board(await cache.GetAsync(ct), user));
    }

    private static async Task<Results<Ok<RtpBoardDto>, ProblemHttpResult>> SetTarget(int caseId, int criterionId, RtpTargetDto request, HttpContext http,
        RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role != UserRole.Physio)
        {
            return Problem(StatusCodes.Status403Forbidden, "Medical staff only", "Only the medical team sets return-to-play criteria.");
        }
        if (request.TargetPct is < MinTargetPct or > MaxTargetPct || double.IsNaN(request.TargetPct))
        {
            return Problem(StatusCodes.Status400BadRequest, "Target out of range", $"Targets are {MinTargetPct}–{MaxTargetPct}% of the player's own reference.");
        }
        var criterion = await db.RtpCriteria.Include(c => c.RtpCase).ThenInclude(r => r.Injury).FirstOrDefaultAsync(c => c.Id == criterionId && c.RtpCaseId == caseId, ct);
        if (criterion is null)
        {
            return Problem(StatusCodes.Status404NotFound, "No such criterion", $"Case {caseId} has no criterion {criterionId}.");
        }
        criterion.Target = Math.Round(request.TargetPct, 1);
        Audit(db, user, "Write", $"RtpCriterion:{criterion.Metric}", criterion.RtpCase.Injury.AthleteId);
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(Board(await cache.GetAsync(ct), user));
    }

    // ------------------------------------------------------------------ the board

    private static RtpBoardDto Board(SquadData data, CurrentUser user)
    {
        var from = data.Today.AddDays(-ClosedCasesShownDays);
        var cases = data.RtpCases
            .Where(c => c.Injury.ReturnedOn is null || c.Injury.ReturnedOn >= from)
            .OrderBy(c => c.Injury.ReturnedOn is not null).ThenBy(c => c.Injury.DateOfInjury)
            .Select(c => Card(data, c, user)).ToList();
        string? signOffAs = user.Role switch { UserRole.Physio => "Physio", UserRole.HeadOfPerformance => "Performance", _ => null };
        return new RtpBoardDto(data.Today, Stages, cases, user.Role == UserRole.Physio, signOffAs, CriteriaNote);
    }

    /// <summary>One case with its criteria worked out live (also used by the weekly report, with an earlier day).</summary>
    /// <param name="asOfLimit">Work the values out as of this day instead of today (never after the day the player returned).</param>
    internal static RtpCardDto Card(SquadData data, RtpCase rtpCase, CurrentUser user, DateOnly? asOfLimit = null)
    {
        var injury = rtpCase.Injury;
        var athlete = data.Find(injury.AthleteId)!;
        var today = data.Today;
        var signOff = new RtpSignOffDto(rtpCase.PhysioSignOffBy, rtpCase.PhysioSignOffUtc, rtpCase.PerformanceSignOffBy, rtpCase.PerformanceSignOffUtc);
        int daysInStage = today.DayNumber - rtpCase.StageEnteredOn.DayNumber;
        bool closed = injury.ReturnedOn is not null;

        // Injuries and return to play are health data: without health & medical consent the card shows no detail.
        if (!data.HasConsent(athlete, ConsentType.HealthMedical))
        {
            return new RtpCardDto(rtpCase.Id, athlete.Id, athlete.FullName, athlete.ShirtNumber, athlete.PositionLabel, "NotConsented", null,
                rtpCase.Stage.ToString(), rtpCase.StageEnteredOn, daysInStage, [], signOff, [], null, closed);
        }
        var injuryDto = new RtpInjuryDto(injury.BodyRegion, injury.Type, injury.Severity.ToString(), injury.DateOfInjury,
            today.DayNumber - injury.DateOfInjury.DayNumber, injury.ExpectedReturn, injury.ReturnedOn, user.CanReadMedicalNotes(athlete.Id) ? injury.Notes : null);

        bool performance = data.HasConsent(athlete, ConsentType.GpsPerformance);
        // Closed cases are judged on the day they returned, so the values shown are the ones the decision was made on.
        var asOf = injury.ReturnedOn ?? today;
        if (asOfLimit is { } limit && limit < asOf)
        {
            asOf = limit;
        }
        var config = data.Config;
        var participation = data.Participations.Where(p => p.AthleteId == athlete.Id).ToDictionary(p => p.SessionId, p => p.DurationMin);
        var sessions = data.Gps.Where(g => g.AthleteId == athlete.Id)
            .Select(g => new RtpSessionInput(g.Session.Date, g.Session.Type == SessionType.Match, participation.GetValueOrDefault(g.SessionId), g.MaxSpeedMs, g.HsrDistanceM))
            .ToList();
        double? baselineMss = data.BaselineTests
            .Where(b => b.AthleteId == athlete.Id && b.TestType == BaselineTestType.MaxSpeed && b.State == BaselineTestState.Completed && b.Value != null && b.TestedOn <= injury.DateOfInjury)
            .OrderBy(b => b.TestedOn).LastOrDefault()?.Value;
        var snapshot = performance ? data.Analyse(athlete, asOf) : null;
        var daily = snapshot?.Load.Daily ?? [];
        var cmj = performance ? data.InputFor(athlete, asOf).Cmj : [];

        var criteria = data.RtpCriteria.Where(c => c.RtpCaseId == rtpCase.Id).OrderBy(c => c.Metric).Select(c =>
        {
            var (label, unit, formula) = Describe(c.Metric, c.Target, config.RtpExposureWindowDays, config.RtpMatchDemandMatches, config.RtpFullMatchMinMinutes);
            var value = !performance
                ? RtpValue.NotYet("GPS & performance consent is off")
                : c.Metric switch
                {
                    RtpMetric.MaxSpeedPctOfBaselineMss => RtpCriteria.MaxSpeedPctOfMss(sessions, baselineMss, injury.DateOfInjury, asOf, config),
                    RtpMetric.CmjPctOfBaseline => RtpCriteria.CmjPctOfPreInjury(cmj, injury.DateOfInjury, asOf, config),
                    RtpMetric.ChronicLoadPctOfPreInjury => RtpCriteria.ChronicLoadPctOfPreInjury(daily, injury.DateOfInjury, asOf, config),
                    _ => RtpCriteria.HsrPctOfMatchDemand(sessions, injury.DateOfInjury, asOf, config),
                };
            // "Met" is judged on the rounded % shown, so "90%" under "≥ 90%" never reads "not yet".
            double? shown = Round(value.Percent, 0);
            bool? met = shown is { } pct ? (c.Operator == CriterionOperator.GreaterOrEqual ? pct >= c.Target : pct <= c.Target) : null;
            int digits = c.Metric switch { RtpMetric.MaxSpeedPctOfBaselineMss => 2, RtpMetric.CmjPctOfBaseline => 1, _ => 0 }; // m/s, cm, AU/day and m
            return new RtpCriterionLiveDto(c.Id, c.Metric.ToString(), label, c.Operator.ToString(), c.Target, shown, Round(value.Current, digits),
                Round(value.Reference, digits), unit, value.CurrentOn, met, value.Missing, formula);
        }).ToList();

        var curve = performance ? RtpCriteria.ChronicCurve(daily, injury.DateOfInjury.AddDays(-CurveDaysBeforeInjury), config) : [];
        var preInjury = performance ? RtpCriteria.ChronicLoadPctOfPreInjury(daily, injury.DateOfInjury, asOf, config).Reference : null;
        return new RtpCardDto(rtpCase.Id, athlete.Id, athlete.FullName, athlete.ShirtNumber, athlete.PositionLabel, "Available", injuryDto,
            rtpCase.Stage.ToString(), rtpCase.StageEnteredOn, daysInStage, criteria, signOff,
            [.. curve.Select(p => new ChronicPointDto(p.Date, Math.Round(p.ChronicAu, 1)))], Round(preInjury, 1), closed);
    }

    /// <summary>The label, unit and formula of a criterion, worded for staff.</summary>
    private static (string Label, string Unit, string Formula) Describe(RtpMetric metric, double target, int windowDays, int matches, int fullMinutes)
    {
        string t = target.ToString("0.#", CultureInfo.InvariantCulture);
        return metric switch
        {
            RtpMetric.MaxSpeedPctOfBaselineMss => ($"Max speed ≥ {t}% of baseline MSS", "m/s",
                $"Best GPS peak speed in a session in the last {windowDays} days since the injury ÷ the last maximal sprint speed test before the injury (GPS peak vs timing-gate test)."),
            RtpMetric.CmjPctOfBaseline => ($"CMJ ≥ {t}% of pre-injury", "cm",
                "Latest jump test since the injury ÷ the mean of the last 4 tests before it (each test = mean of the best 2 of 3 jumps; Claudino et al. 2017)."),
            RtpMetric.ChronicLoadPctOfPreInjury => ($"Chronic load ≥ {t}% of pre-injury", "AU/day",
                "Chronic load today (EWMA, 28 days; Williams et al. 2017) ÷ chronic load on the day before the injury."),
            _ => ($"HSR ≥ {t}% of own match demand", "m",
                $"Most high-speed running in one session in the last {windowDays} days since the injury ÷ the athlete's match demand: the mean HSR per 90 min of the last {matches} full matches (≥ {fullMinutes} min) before it."),
        };
    }

    private static double? Round(double? value, int digits) => value is { } v ? Math.Round(v, digits) : null;

    private static void Audit(RedlineDbContext db, CurrentUser user, string action, string entity, int? athleteId) =>
        db.AuditLogs.Add(new AuditLog
        {
            Actor = user.Actor, Role = user.Role.ToString(), Action = action, Entity = entity,
            EntityId = athleteId?.ToString(CultureInfo.InvariantCulture), TimestampUtc = DateTime.UtcNow,
        });

    private static ProblemHttpResult Forbidden() =>
        Problem(StatusCodes.Status403Forbidden, "Not available for your role", "The return-to-play board is for the medical team and the head of performance.");

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
