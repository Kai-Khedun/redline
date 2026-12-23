using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Onboarding;

/// <summary>
/// The athlete app (brief §4.6, §8: POST /api/checkins/wellness and /rpe). The Athlete role only, and only their own
/// data. Each write needs the consent that covers it; data dates use the demo's today.
/// </summary>
public static class MeEndpoints
{
    /// <summary>Sessions from today and this many days back can still be rated.</summary>
    private const int RateDaysBack = 1;

    /// <summary>Plausible ranges for the optional check-in fields.</summary>
    private const double MaxSleepHours = 14, MinRmssdMs = 5, MaxRmssdMs = 250;

    private const int MinRestingHr = 30, MaxRestingHr = 100;

    public static void MapMeApi(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api").WithTags("Athlete app").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status400BadRequest);
        me.MapGet("/me", GetMe);
        me.MapGet("/me/card", GetCard);
        me.MapPost("/checkins/wellness", CheckIn);
        me.MapPost("/checkins/rpe", Rate);
        me.MapGet("/me/consent", GetConsent);
        me.MapPost("/me/consent", SetConsent);
    }

    private static async Task<Results<Ok<MeDto>, ProblemHttpResult>> GetMe(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct) =>
        Athlete(http) is not { } id ? NotAthlete() : TypedResults.Ok(await ViewAsync(db, await cache.GetAsync(ct), id, ct));

    private static async Task<Results<Ok<MintCardDto>, ProblemHttpResult>> GetCard(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (Athlete(http) is not { } id)
        {
            return NotAthlete();
        }
        var data = await cache.GetAsync(ct);
        return TypedResults.Ok(await OnboardingEndpoints.CardAsync(db, id, data.Find(id)!.IsMinorOn(data.Today), data.Club.Name, DateTime.UtcNow, ct));
    }

    /// <summary>The morning check-in: upserts today's answers (and HRV if given). Needs HRV &amp; wellness consent.</summary>
    private static async Task<Results<Ok<MeDto>, ProblemHttpResult>> CheckIn(CheckInDto request, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (Athlete(http) is not { } id)
        {
            return NotAthlete();
        }
        var data = await cache.GetAsync(ct);
        if (!await ActiveAsync(db, data, id, ConsentType.HrvWellness, ct))
        {
            return Problem(StatusCodes.Status409Conflict, "Consent needed", "The check-in needs HRV & wellness consent. You can switch it on in My privacy.");
        }
        int[] answers = [request.Fatigue, request.Sleep, request.Soreness, request.Stress, request.Mood];
        if (answers.Any(a => a is < 1 or > 5))
        {
            return Problem(StatusCodes.Status400BadRequest, "Please check your answers", "Each answer is 1 to 5.");
        }
        if (request.SleepHours is < 0 or > MaxSleepHours || request.RmssdMs is < MinRmssdMs or > MaxRmssdMs || request.RestingHr is < MinRestingHr or > MaxRestingHr)
        {
            return Problem(StatusCodes.Status400BadRequest, "Please check your answers",
                $"Sleep 0–{MaxSleepHours} h, HRV (RMSSD) {MinRmssdMs}–{MaxRmssdMs} ms, resting heart rate {MinRestingHr}–{MaxRestingHr} bpm.");
        }
        var today = data.Today;
        var reading = await db.HrvReadings.FirstOrDefaultAsync(h => h.AthleteId == id && h.Date == today, ct);
        if (request.RestingHr is not null && request.RmssdMs is null && reading is null)
        {
            // Resting heart rate is stored with the morning HRV reading, so it is never silently dropped.
            return Problem(StatusCodes.Status400BadRequest, "Please check your answers", "Resting heart rate is saved with your HRV reading: add your RMSSD too, or leave both empty.");
        }
        var entry = await db.WellnessEntries.FirstOrDefaultAsync(w => w.AthleteId == id && w.Date == today, ct);
        if (entry is null)
        {
            entry = new WellnessEntry { AthleteId = id, Date = today };
            db.WellnessEntries.Add(entry);
        }
        (entry.Fatigue, entry.Sleep, entry.Soreness, entry.Stress, entry.Mood, entry.SleepHours) =
            (request.Fatigue, request.Sleep, request.Soreness, request.Stress, request.Mood, request.SleepHours);
        if (request.RmssdMs is { } rmssd)
        {
            if (reading is null)
            {
                reading = new HrvReading { AthleteId = id, Date = today };
                db.HrvReadings.Add(reading);
            }
            reading.RmssdMs = rmssd;
        }
        if (reading is not null && request.RestingHr is not null)
        {
            reading.RestingHr = request.RestingHr;
        }
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(await ViewAsync(db, await cache.GetAsync(ct), id, ct));
    }

    /// <summary>Post-session RPE (CR-10) for today's or yesterday's sessions. Needs GPS &amp; performance consent.</summary>
    private static async Task<Results<Ok<MeDto>, ProblemHttpResult>> Rate(RpeDto request, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (Athlete(http) is not { } id)
        {
            return NotAthlete();
        }
        var data = await cache.GetAsync(ct);
        if (!await ActiveAsync(db, data, id, ConsentType.GpsPerformance, ct))
        {
            return Problem(StatusCodes.Status409Conflict, "Consent needed", "Session ratings are covered by GPS & performance consent.");
        }
        if (request.Rpe is < 0 or > 10)
        {
            return Problem(StatusCodes.Status400BadRequest, "Please check your answer", "Rate the session from 0 (rest) to 10 (maximal).");
        }
        var from = data.Today.AddDays(-RateDaysBack);
        var participation = await db.SessionParticipations.Include(p => p.Session)
            .FirstOrDefaultAsync(p => p.AthleteId == id && p.SessionId == request.SessionId && p.Session.Date >= from && p.Session.Date <= data.Today, ct);
        if (participation is null)
        {
            return Problem(StatusCodes.Status404NotFound, "No such session", "You can rate your own sessions from today and yesterday.");
        }
        participation.Rpe = request.Rpe;
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(await ViewAsync(db, await cache.GetAsync(ct), id, ct));
    }

    private static async Task<Results<Ok<ConsentCentreDto>, ProblemHttpResult>> GetConsent(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct) =>
        Athlete(http) is not { } id ? NotAthlete() : TypedResults.Ok(await CentreAsync(db, await cache.GetAsync(ct), id, null, ct));

    /// <summary>Changes consent from the Consent Centre: same rules as onboarding (<see cref="ConsentService"/>), effective at once.</summary>
    private static async Task<Results<Ok<ConsentCentreDto>, ProblemHttpResult>> SetConsent(ConsentChoicesDto request, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (Athlete(http) is not { } id)
        {
            return NotAthlete();
        }
        if (ConsentService.Parse(request.Choices) is not { } choices)
        {
            return Problem(StatusCodes.Status400BadRequest, "Please check your choices", $"Give a yes or no for every consent type: {string.Join(", ", Enum.GetNames<ConsentType>())}.");
        }
        var data = await cache.GetAsync(ct);
        var athlete = data.Find(id)!;
        var outcome = await ConsentService.ApplyAsync(db, id, athlete.IsMinorOn(data.Today), choices, request.Guardian, DateTime.UtcNow, ct);
        if (outcome.Error is { } error)
        {
            return Problem(StatusCodes.Status400BadRequest, "Please check your choices", error);
        }
        cache.Invalidate(); // takes effect for every staff view at once
        return TypedResults.Ok(await CentreAsync(db, await cache.GetAsync(ct), id, outcome.GuardianLink, ct));
    }

    private static async Task<ConsentCentreDto> CentreAsync(RedlineDbContext db, SquadData data, int id, string? guardianLink, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var history = await db.ConsentRecords.AsNoTracking().Where(c => c.AthleteId == id).OrderByDescending(c => c.TimestampUtc).ThenByDescending(c => c.Id)
            .Select(c => new ConsentHistoryDto(c.ConsentType.ToString(), c.Granted, c.GivenBy.ToString(), c.TimestampUtc, c.Version)).ToListAsync(ct);
        var guardian = await db.Guardians.AsNoTracking().Where(g => g.AthleteId == id).OrderBy(g => g.Id).FirstOrDefaultAsync(ct);
        bool isMinor = data.Find(id)!.IsMinorOn(data.Today);
        // Turned 18 with a guardian's "yes" still the latest word on something: that "yes" no longer counts.
        var latest = await OnboardingRules.LatestConsentsAsync(db, id, now, ct);
        bool turnedEighteen = !isMinor && latest.Values.Any(r => r.Granted && r.GivenBy == ConsentGivenBy.Guardian);
        return new ConsentCentreDto(isMinor, OnboardingRules.ConsentVersion, await ConsentService.ChoicesAsync(db, id, isMinor, now, ct),
            guardian is null ? null : new GuardianDto(guardian.Name, guardian.Email, guardian.Relationship), history, guardianLink, turnedEighteen);
    }

    private static async Task<MeDto> ViewAsync(RedlineDbContext db, SquadData data, int id, CancellationToken ct)
    {
        var athlete = data.Find(id)!;
        var today = data.Today;
        bool wellness = data.HasConsent(athlete, ConsentType.HrvWellness);
        bool performance = data.HasConsent(athlete, ConsentType.GpsPerformance);
        var entries = wellness ? data.Wellness.Where(w => w.AthleteId == id).ToDictionary(w => w.Date) : [];
        var hrv = wellness ? data.Hrv.FirstOrDefault(h => h.AthleteId == id && h.Date == today) : null;
        CheckInDto? todayCheckIn = entries.TryGetValue(today, out var t)
            ? new CheckInDto(t.Fatigue, t.Sleep, t.Soreness, t.Stress, t.Mood, t.SleepHours, hrv?.RmssdMs, hrv?.RestingHr)
            : null;
        var mine = performance ? data.Participations.Where(p => p.AthleteId == id).ToList() : [];
        var sessions = mine.Where(p => p.Session.Date >= today.AddDays(-RateDaysBack) && p.Session.Date <= today)
            .OrderByDescending(p => p.Session.Date).Select(p => new SessionToRateDto(p.SessionId, p.Session.Date, p.Session.Title, p.DurationMin, p.Rpe)).ToList();

        // The week from the engine's own daily series (rest days 0; missing RPEs imputed as in Player 360). Days before the
        // player joined aren't in it: they are unknown, never 0.
        var daily = performance ? data.Analyse(athlete, today).Load.Daily.ToDictionary(d => d.Date, d => d.LoadAu) : [];
        var days = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).Select(d => new MyDayDto(
            d,
            daily.TryGetValue(d, out double load) ? Math.Round(load, 0) : null,
            entries.TryGetValue(d, out var e) ? Math.Round((e.Fatigue + e.Sleep + e.Soreness + e.Stress + e.Mood) / 5.0, 1) : null)).ToList();
        double? Sum(int fromDaysAgo, int toDaysAgo) => daily.ContainsKey(today.AddDays(-fromDaysAgo))
            ? Enumerable.Range(toDaysAgo, fromDaysAgo - toDaysAgo + 1).Sum(i => daily.GetValueOrDefault(today.AddDays(-i)))
            : null;
        var week = new MyWeekDto(days, Sum(6, 0), Sum(13, 7), mine.Count(p => p.Session.Date > today.AddDays(-7) && p.Session.Date <= today), days.Count(d => d.WellnessMean is not null));

        var reminder = await db.Athletes.AsNoTracking().Where(a => a.Id == id).Select(a => a.CheckInReminder).FirstOrDefaultAsync(ct);
        return new MeDto(id, athlete.FirstName, athlete.IsMinorOn(today), today, wellness, performance, todayCheckIn,
            reminder?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), sessions, week,
            Rtp.RtpEndpoints.ForAthlete(data, id, new CurrentUser(UserRole.Athlete, id, $"athlete-{id}")));
    }

    private static Task<bool> ActiveAsync(RedlineDbContext db, SquadData data, int athleteId, ConsentType type, CancellationToken ct) =>
        ConsentService.IsActiveAsync(db, athleteId, data.Find(athleteId)!.IsMinorOn(data.Today), type, DateTime.UtcNow, ct);

    private static int? Athlete(HttpContext http) =>
        CurrentUserFilter.Current(http) is { Role: UserRole.Athlete, AthleteId: { } id } ? id : null;

    private static ProblemHttpResult NotAthlete() =>
        Problem(StatusCodes.Status403Forbidden, "For athletes", "The athlete app shows an athlete their own data. Switch to the Athlete role.");

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
