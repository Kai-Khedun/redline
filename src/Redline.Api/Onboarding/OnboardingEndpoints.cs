using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics.Card;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Onboarding;

/// <summary>
/// Onboarding (brief §4.5, §8). Staff create magic links and watch the tracker; the athlete works through the steps
/// with their link (no login), and can set up their own login once the card is minted; an under-18's guardian confirms consent with their own link. Every write is checked on
/// the server: the consent a step needs, the guardian rule for minors, and the plausible range of each value.
/// Data dates use the demo's today; consent and progress timestamps use the real clock.
/// </summary>
public static class OnboardingEndpoints
{
    public static void MapOnboardingApi(this IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api/onboarding").WithTags("Onboarding").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest);
        staff.MapPost("/invite", CreateInvite);
        staff.MapGet("/tracker", Tracker);
        staff.MapGet("/health-screen/{athleteId:int}", GetHealthScreen);
        staff.MapPost("/health-screen/{athleteId:int}/clear", ClearMedicalReview);

        var join = app.MapGroup("/api/onboarding/{token}").WithTags("Onboarding (athlete link)");
        join.MapGet("/", GetOnboarding);
        join.MapPost("/welcome", Welcome);
        join.MapPost("/consent", Consent);
        join.MapPost("/profile", Profile);
        join.MapPost("/health", Health);
        join.MapPost("/baselines", Baselines);
        join.MapPost("/device", Device);
        join.MapPost("/checkin", CheckIn);
        join.MapGet("/card", GetCard);
        join.MapPost("/card", MintCard);

        var guardian = app.MapGroup("/api/guardian/{token}").WithTags("Onboarding (guardian link)");
        guardian.MapGet("/", GetGuardian);
        guardian.MapPost("/consent", GuardianConsent);
    }

    // ------------------------------------------------------------------ staff

    private static async Task<Results<Ok<InviteLinkDto>, ProblemHttpResult>> CreateInvite(CreateInviteDto request, HttpContext http, RedlineDbContext db, CancellationToken ct)
    {
        if (CurrentUserFilter.Current(http).Role != UserRole.HeadOfPerformance)
        {
            return Problem(StatusCodes.Status403Forbidden, "Not available for your role", "Only the Head of Performance manages onboarding.");
        }
        if (!await db.Athletes.AnyAsync(a => a.Id == request.AthleteId, ct))
        {
            return Problem(StatusCodes.Status404NotFound, "Unknown athlete", $"No athlete {request.AthleteId}.");
        }
        var now = DateTime.UtcNow;
        var (token, invite) = await InviteTokens.IssueAsync(db, request.AthleteId, InviteKind.Athlete, null, now, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new InviteLinkDto(request.AthleteId, $"/join/{token}", invite.ExpiresUtc));
    }

    private static async Task<Results<Ok<List<TrackerRowDto>>, ProblemHttpResult>> Tracker(HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (CurrentUserFilter.Current(http).Role is not (UserRole.HeadOfPerformance or UserRole.Physio))
        {
            return Problem(StatusCodes.Status403Forbidden, "Not available for your role", "The onboarding tracker is for the Head of Performance and medical staff.");
        }
        bool medical = CurrentUserFilter.Current(http).Role == UserRole.Physio;
        var data = await cache.GetAsync(ct);
        var progress = await db.OnboardingProgress.AsNoTracking().ToListAsync(ct);
        var scheduled = await db.BaselineTests.AsNoTracking().Where(b => b.State == BaselineTestState.Scheduled).ToListAsync(ct);
        var reviews = medical ? await db.HealthScreens.AsNoTracking().Where(h => h.MedicalReviewNeeded).ToListAsync(ct) : [];
        var rows = data.Athletes.OrderBy(a => a.ShirtNumber).Select(a =>
        {
            // A step skipped because consent is off shows as done: staff never learn who said no. Only the
            // guardian step says "not applicable", and that is about age, not a choice.
            var steps = OnboardingRules.Order.ToDictionary(s => s, s =>
            {
                var state = progress.FirstOrDefault(p => p.AthleteId == a.Id && p.Step == s)?.State ?? OnboardingState.NotStarted;
                return state == OnboardingState.NotRequired && s != OnboardingStep.GuardianConsent ? OnboardingState.Complete : state;
            });
            var next = OnboardingRules.NextStep(steps);
            var flagged = reviews.Where(h => h.AthleteId == a.Id).ToList();
            string? review = flagged.Count == 0 ? null : flagged.Any(h => h.MedicalClearedUtc is null) ? "Needed" : "Cleared";
            string? missing = next switch
            {
                null => null,
                OnboardingStep.GuardianConsent => "Waiting for guardian consent",
                OnboardingStep.BaselineTests when scheduled.Any(b => b.AthleteId == a.Id) =>
                    "Baseline tests: " + string.Join(", ", scheduled.Where(b => b.AthleteId == a.Id).Select(b => $"{b.TestType} scheduled {b.TestedOn:d MMM}")),
                { } step => $"{step}: {steps[step]}",
            };
            return new TrackerRowDto(a.Id, a.FullName, a.ShirtNumber, a.IsMinorOn(data.Today),
                [.. steps.Select(s => new StepStateDto(s.Key.ToString(), s.Value.ToString()))], missing, next is null, review);
        }).ToList();
        return TypedResults.Ok(rows);
    }

    /// <summary>The latest health screen, for the medical team only (POPIA s32); every read is audited.</summary>
    private static async Task<Results<Ok<HealthScreenViewDto>, ProblemHttpResult>> GetHealthScreen(int athleteId, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role != UserRole.Physio)
        {
            return Problem(StatusCodes.Status403Forbidden, "Medical staff only", "Health-screen answers are for the club's medical team.");
        }
        var data = await cache.GetAsync(ct);
        if (data.Find(athleteId) is not { } athlete)
        {
            return Problem(StatusCodes.Status404NotFound, "Unknown athlete", $"No athlete {athleteId}.");
        }
        var screens = await db.HealthScreens.AsNoTracking().Include(h => h.Answers).Include(h => h.PreviousInjuries)
            .Where(h => h.AthleteId == athleteId).OrderByDescending(h => h.CompletedUtc).ToListAsync(ct);
        string review = !screens.Any(h => h.MedicalReviewNeeded) ? "None" : screens.Any(h => h.MedicalReviewNeeded && h.MedicalClearedUtc is null) ? "Needed" : "Cleared";
        bool consented = data.HasConsent(athlete, ConsentType.HealthMedical);
        if (screens.Count == 0 || !consented)
        {
            // Without active health consent only the review state is shown: it protects the athlete, it reveals no answer.
            return TypedResults.Ok(new HealthScreenViewDto(athleteId, consented ? "NoScreen" : "NotConsented", null, review, [], []));
        }
        var latest = screens[0];
        db.AuditLogs.Add(new AuditLog
        {
            Actor = user.Actor, Role = user.Role.ToString(), Action = "Read", Entity = "HealthScreen",
            EntityId = athleteId.ToString(CultureInfo.InvariantCulture), TimestampUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new HealthScreenViewDto(athleteId, "Available", latest.CompletedUtc, review,
            [.. latest.Answers.OrderBy(a => a.QuestionKey).Select(a => new HealthAnswerDto(a.QuestionKey, a.Answer, OnboardingRules.CardiacQuestions.Contains(a.QuestionKey)))],
            [.. latest.PreviousInjuries.Select(i => new ReportedInjuryDto(i.BodyRegion, i.Side.ToString(), i.Year, i.Kind.ToString()))]));
    }

    /// <summary>The medical team records that a doctor has cleared the athlete: maximal tests open again.</summary>
    private static async Task<Results<Ok<HealthScreenViewDto>, ProblemHttpResult>> ClearMedicalReview(int athleteId, HttpContext http, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var user = CurrentUserFilter.Current(http);
        if (user.Role != UserRole.Physio)
        {
            return Problem(StatusCodes.Status403Forbidden, "Medical staff only", "Only the club's medical team records a doctor's clearance.");
        }
        var open = await db.HealthScreens.Where(h => h.AthleteId == athleteId && h.MedicalReviewNeeded && h.MedicalClearedUtc == null).ToListAsync(ct);
        if (open.Count == 0)
        {
            return Problem(StatusCodes.Status409Conflict, "Nothing to clear", "There is no open medical review for this athlete.");
        }
        var now = DateTime.UtcNow;
        open.ForEach(h => h.MedicalClearedUtc = now);
        db.AuditLogs.Add(new AuditLog
        {
            Actor = user.Actor, Role = user.Role.ToString(), Action = "Write", Entity = "MedicalClearance",
            EntityId = athleteId.ToString(CultureInfo.InvariantCulture), TimestampUtc = now,
        });
        await db.SaveChangesAsync(ct);
        return await GetHealthScreen(athleteId, http, db, cache, ct);
    }

    // ------------------------------------------------------------------ athlete link

    private sealed record Link(OnboardingInvite Invite, Athlete Athlete, SquadData Data, bool IsMinor, DateTime Now);

    private static async Task<Link?> ResolveAsync(string token, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var invite = await InviteTokens.FindAsync(db, token, InviteKind.Athlete, now, ct);
        if (invite is null)
        {
            return null;
        }
        var data = await cache.GetAsync(ct);
        return new Link(invite, invite.Athlete, data, invite.Athlete.IsMinorOn(data.Today), now);
    }

    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> GetOnboarding(string token, RedlineDbContext db, SquadDataCache cache, CancellationToken ct) =>
        await ResolveAsync(token, db, cache, ct) is { } link ? TypedResults.Ok(await ViewAsync(link, db, null, ct)) : NoLink();

    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> Welcome(string token, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        await OnboardingRules.SetStepAsync(db, link.Athlete.Id, OnboardingStep.Welcome, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ViewAsync(link, db, null, ct));
    }

    /// <summary>
    /// Consent (POPIA s18 notice shown in the app). Adults: each change is a new versioned, timestamped record.
    /// Under-18s: switching something off takes effect at once; switching something on becomes a request that only
    /// the guardian's own link can confirm (ss34–35). A guardian must be on file (or given here) for that.
    /// </summary>
    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> Consent(string token, ConsentChoicesDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        if (ConsentService.Parse(request.Choices) is not { } choices)
        {
            return Invalid($"Give a yes or no for every consent type: {string.Join(", ", Enum.GetNames<ConsentType>())}.");
        }
        var athlete = await db.Athletes.FirstAsync(a => a.Id == link.Athlete.Id, ct);
        var outcome = await ConsentService.ApplyAsync(db, athlete.Id, link.IsMinor, choices, request.Guardian, link.Now, ct);
        if (outcome.Error is { } error)
        {
            return Invalid(error);
        }
        string? guardianLink = outcome.GuardianLink;

        await OnboardingRules.SetStepAsync(db, athlete.Id, OnboardingStep.Consent, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        cache.Invalidate(); // consent changes take effect immediately for every staff view
        return TypedResults.Ok(await ViewAsync(link, db, guardianLink, ct));
    }

    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> Profile(string token, ProfileUpdateDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        if (!Enum.TryParse<Position>(request.Position, true, out var position) || !Enum.IsDefined(position)
            || !Enum.TryParse<DominantFoot>(request.DominantFoot, true, out var foot) || !Enum.IsDefined(foot))
        {
            return Invalid("Choose a position (GK, CB, FB, CM, W, FW) and a dominant foot (Left, Right, Both).");
        }
        var athlete = await db.Athletes.FirstAsync(a => a.Id == link.Athlete.Id, ct);
        // The date of birth decides whether the guardian rule applies, so it comes from club registration only.
        if (request.DateOfBirth != athlete.DateOfBirth)
        {
            return Invalid("Your date of birth comes from your club registration. Ask staff to correct it.");
        }
        if (request.HeightCm is < OnboardingRules.MinHeightCm or > OnboardingRules.MaxHeightCm || request.MassKg is < OnboardingRules.MinMassKg or > OnboardingRules.MaxMassKg)
        {
            return Invalid($"Height must be {OnboardingRules.MinHeightCm}–{OnboardingRules.MaxHeightCm} cm and body mass {OnboardingRules.MinMassKg}–{OnboardingRules.MaxMassKg} kg.");
        }
        if (athlete.Position != position)
        {
            athlete.PositionLabel = OnboardingRules.Label(position);
        }
        athlete.Position = position;
        athlete.DominantFoot = foot;
        athlete.HeightCm = Math.Round(request.HeightCm, 1);
        athlete.MassKg = Math.Round(request.MassKg, 1);
        await OnboardingRules.SetStepAsync(db, athlete.Id, OnboardingStep.Profile, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(await ViewAsync(link, db, null, ct));
    }

    /// <summary>The health screen: only with active health &amp; medical consent; medical staff only afterwards (s32).</summary>
    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> Health(string token, HealthScreenDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        if (!await ActiveAsync(db, link, ConsentType.HealthMedical, ct))
        {
            return Problem(StatusCodes.Status409Conflict, "Health consent needed", "The health screen needs health & medical consent" + (link.IsMinor ? " confirmed by your guardian." : "."));
        }
        if (request.Answers.Keys.Any(k => !OnboardingRules.HealthQuestions.Contains(k)))
        {
            return Invalid("Unknown health question.");
        }
        int year = link.Data.Today.Year;
        foreach (var injury in request.Injuries)
        {
            if (!OnboardingRules.BodyRegions.Contains(injury.BodyRegion) || !Enum.TryParse<BodySide>(injury.Side, true, out _)
                || !Enum.TryParse<ReportedInjuryKind>(injury.Kind, true, out _) || injury.Year < year - 30 || injury.Year > year)
            {
                return Invalid($"Each earlier injury needs a body region, a side (Left, Right, Central), a kind and a year between {year - 30} and {year}.");
            }
        }
        db.HealthScreens.Add(new HealthScreen
        {
            AthleteId = link.Athlete.Id,
            CompletedUtc = link.Now,
            MedicalReviewNeeded = request.Answers.Any(a => a.Value && OnboardingRules.CardiacQuestions.Contains(a.Key)),
            Answers = [.. request.Answers.Select(a => new HealthScreenAnswer { QuestionKey = a.Key, Answer = a.Value })],
            PreviousInjuries = [.. request.Injuries.Select(i => new ReportedInjury
            {
                BodyRegion = i.BodyRegion,
                Side = Enum.Parse<BodySide>(i.Side, true),
                Year = i.Year,
                Kind = Enum.Parse<ReportedInjuryKind>(i.Kind, true),
            })],
        });
        db.AuditLogs.Add(new AuditLog
        {
            Actor = $"athlete-{link.Athlete.Id} (onboarding link)",
            Role = "Athlete",
            Action = "Write",
            Entity = "HealthScreen",
            EntityId = link.Athlete.Id.ToString(CultureInfo.InvariantCulture),
            TimestampUtc = link.Now,
        });
        await OnboardingRules.SetStepAsync(db, link.Athlete.Id, OnboardingStep.HealthScreen, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ViewAsync(link, db, null, ct));
    }

    /// <summary>Baseline tests: a value (done today) or a scheduled date; each needs the consent that covers it.</summary>
    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> Baselines(string token, BaselinesUpdateDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        var rules = OnboardingRules.Tests.ToDictionary(t => t.Type);
        var today = link.Data.Today;
        bool reviewOpen = await MedicalReviewOpenAsync(db, link.Athlete.Id, ct);
        foreach (var entry in request.Tests)
        {
            if (!Enum.TryParse<BaselineTestType>(entry.Type, true, out var type) || !rules.TryGetValue(type, out var rule))
            {
                return Invalid($"Unknown test '{entry.Type}'.");
            }
            if (!await ActiveAsync(db, link, rule.Consent, ct))
            {
                return Problem(StatusCodes.Status409Conflict, "Consent needed", $"{type} is covered by {rule.Consent} consent, which isn't active.");
            }
            if ((entry.Value is null) == (entry.ScheduledOn is null))
            {
                return Invalid($"{type}: give either a result or a date it's scheduled for.");
            }
            if (entry.Value is { } v && (v < rule.Min || v > rule.Max))
            {
                return Invalid($"{type} must be between {rule.Min} and {rule.Max} {rule.Unit}.");
            }
            if (entry.Value is { } staged && rule.Step is { } step && Math.Abs(staged / step - Math.Round(staged / step)) > 1e-9)
            {
                return Invalid($"{type} results come in steps of {step} {rule.Unit} (the last stage completed).");
            }
            if (entry.Value is not null && reviewOpen && OnboardingRules.MaximalTests.Contains(type))
            {
                return Problem(StatusCodes.Status409Conflict, "See the club doctor first",
                    "Please see the club doctor before any maximal tests (sprints, 30-15 IFT, Yo-Yo). You can still schedule them.");
            }
            if (entry.ScheduledOn is { } when && when < today)
            {
                return Invalid($"{type}: a scheduled test can't be in the past.");
            }
            var open = await db.BaselineTests.FirstOrDefaultAsync(b => b.AthleteId == link.Athlete.Id && b.TestType == type && b.State == BaselineTestState.Scheduled, ct);
            var test = open ?? new BaselineTest { AthleteId = link.Athlete.Id, TestType = type, Unit = rule.Unit };
            test.Value = entry.Value;
            test.State = entry.Value is null ? BaselineTestState.Scheduled : BaselineTestState.Completed;
            test.TestedOn = entry.ScheduledOn ?? today;
            test.Notes = "Onboarding";
            if (open is null)
            {
                db.BaselineTests.Add(test);
            }
        }
        if (await LatestValueAsync(db, link.Athlete.Id, BaselineTestType.Sprint10, request) is { } s10
            && await LatestValueAsync(db, link.Athlete.Id, BaselineTestType.Sprint30, request) is { } s30
            && s30 - s10 < OnboardingRules.MinSprint10To30GapS
            && request.Tests.Any(t => t.Value is not null && t.Type is nameof(BaselineTestType.Sprint10) or nameof(BaselineTestType.Sprint30)))
        {
            return Invalid($"The 30 m time ({s30} s) includes the first 10 m ({s10} s), so it should be at least {OnboardingRules.MinSprint10To30GapS} s longer. Please check both.");
        }
        if (request.StandingHeightCm is { } height)
        {
            if (height is < OnboardingRules.MinHeightCm or > OnboardingRules.MaxHeightCm)
            {
                return Invalid($"Standing height must be {OnboardingRules.MinHeightCm}–{OnboardingRules.MaxHeightCm} cm.");
            }
            if (!link.IsMinor || !await ActiveAsync(db, link, ConsentType.HealthMedical, ct))
            {
                return Problem(StatusCodes.Status409Conflict, "Not recorded", "The growth tracker is for under-18s with health & medical consent.");
            }
            db.GrowthMeasurements.Add(new GrowthMeasurement { AthleteId = link.Athlete.Id, Date = today, StandingHeightCm = Math.Round(height, 1), Source = "Onboarding", RecordedUtc = link.Now });
            (await db.Athletes.FirstAsync(a => a.Id == link.Athlete.Id, ct)).HeightCm = Math.Round(height, 1); // the profile shows the latest measurement
        }
        await db.SaveChangesAsync(ct);
        await OnboardingRules.SetStepAsync(db, link.Athlete.Id, OnboardingStep.BaselineTests,
            await BaselinesDoneAsync(db, link, ct) ? OnboardingState.Complete : OnboardingState.InProgress, link.Now, ct);
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(await ViewAsync(link, db, null, ct));
    }

    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> Device(string token, DevicePairDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        if (!await ActiveAsync(db, link, ConsentType.GpsPerformance, ct))
        {
            return Problem(StatusCodes.Status409Conflict, "Consent needed", "Pairing a GPS vest needs GPS & performance consent.");
        }
        string serial = (request.Serial ?? "").Trim().ToUpperInvariant();
        var vest = await db.Devices.FirstOrDefaultAsync(d => d.Serial == serial && d.Type == DeviceType.GpsVest, ct);
        if (vest is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Unknown vest", $"No GPS vest with serial '{serial}'.");
        }
        if (vest.AthleteId is { } owner && owner != link.Athlete.Id)
        {
            return Problem(StatusCodes.Status409Conflict, "Vest in use", "That vest is paired to someone else. Ask staff for a free one.");
        }
        foreach (var old in await db.Devices.Where(d => d.AthleteId == link.Athlete.Id && d.Type == DeviceType.GpsVest && d.Id != vest.Id).ToListAsync(ct))
        {
            old.AthleteId = null;
            old.PairedUtc = null;
        }
        vest.AthleteId = link.Athlete.Id;
        vest.PairedUtc = link.Now;
        await OnboardingRules.SetStepAsync(db, link.Athlete.Id, OnboardingStep.DevicePairing, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return TypedResults.Ok(await ViewAsync(link, db, null, ct));
    }

    private static async Task<Results<Ok<OnboardingDto>, ProblemHttpResult>> CheckIn(string token, CheckInSetupDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        if (!await ActiveAsync(db, link, ConsentType.HrvWellness, ct))
        {
            return Problem(StatusCodes.Status409Conflict, "Consent needed", "The morning check-in needs HRV & wellness consent.");
        }
        if (!TimeOnly.TryParseExact(request.Reminder, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var reminder))
        {
            return Invalid("Give the reminder time as HH:mm, e.g. 07:30.");
        }
        var athlete = await db.Athletes.FirstAsync(a => a.Id == link.Athlete.Id, ct);
        athlete.CheckInReminder = reminder;
        await OnboardingRules.SetStepAsync(db, athlete.Id, OnboardingStep.CheckinSetup, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ViewAsync(link, db, null, ct));
    }

    private static async Task<Results<Ok<MintCardDto>, ProblemHttpResult>> GetCard(string token, RedlineDbContext db, SquadDataCache cache, CancellationToken ct) =>
        await ResolveAsync(token, db, cache, ct) is { } link ? TypedResults.Ok(await CardAsync(link, db, ct)) : NoLink();

    private static async Task<Results<Ok<MintCardDto>, ProblemHttpResult>> MintCard(string token, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        if (await ResolveAsync(token, db, cache, ct) is not { } link)
        {
            return NoLink();
        }
        var card = await CardAsync(link, db, ct);
        if (card.Qualities.Count(q => q.Rating is not null) < AthleteCard.MinRatedForOverall)
        {
            return Problem(StatusCodes.Status409Conflict, "Not enough tests yet", $"The card needs at least {AthleteCard.MinRatedForOverall} tested qualities.");
        }
        await OnboardingRules.SetStepAsync(db, link.Athlete.Id, OnboardingStep.CardMint, OnboardingState.Complete, link.Now, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(card with { Minted = true });
    }

    // ------------------------------------------------------------------ guardian link

    private static async Task<Results<Ok<GuardianViewDto>, ProblemHttpResult>> GetGuardian(string token, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (await InviteTokens.FindAsync(db, token, InviteKind.Guardian, now, ct) is not { } invite)
        {
            return NoLink();
        }
        var data = await cache.GetAsync(ct);
        if (!invite.Athlete.IsMinorOn(data.Today))
        {
            return GrownUp(invite.Athlete);
        }
        return TypedResults.Ok(new GuardianViewDto(invite.Athlete.FirstName, data.Club.Name, invite.Guardian!.Name, OnboardingRules.ConsentVersion,
            await ConsentService.ChoicesAsync(db, invite.AthleteId, isMinor: true, now, ct)));
    }

    /// <summary>The guardian's answers become guardian consent records; pending requests are resolved; the link is used up.</summary>
    private static async Task<Results<Ok<GuardianViewDto>, ProblemHttpResult>> GuardianConsent(string token, GuardianDecisionDto request, RedlineDbContext db, SquadDataCache cache, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (await InviteTokens.FindAsync(db, token, InviteKind.Guardian, now, ct) is not { } invite)
        {
            return NoLink();
        }
        if (!invite.Athlete.IsMinorOn((await cache.GetAsync(ct)).Today))
        {
            return GrownUp(invite.Athlete);
        }
        if (ConsentService.Parse(request.Decisions) is not { } decisions)
        {
            return Invalid($"Give a yes or no for every consent type: {string.Join(", ", Enum.GetNames<ConsentType>())}.");
        }
        var latest = await OnboardingRules.LatestConsentsAsync(db, invite.AthleteId, now, ct);
        var pending = await db.ConsentRequests.Where(r => r.AthleteId == invite.AthleteId && r.ResolvedUtc == null).ToListAsync(ct);
        // The guardian confirms or refuses what the athlete asked for, and can switch off what is on. They can't switch
        // on something the athlete didn't ask for: the athlete's own "no" stands.
        var records = new List<ConsentRecord>();
        foreach (var (type, granted) in decisions)
        {
            bool asked = pending.Any(p => p.ConsentType == type);
            bool active = OnboardingRules.IsActive(latest.GetValueOrDefault(type), isMinor: true);
            if (granted && !asked && !active)
            {
                return Invalid($"{invite.Athlete.FirstName} hasn't asked for {type}. You can confirm their requests or switch things off.");
            }
            if (asked || (active && !granted))
            {
                records.Add(ConsentService.Record(invite.AthleteId, type, granted, ConsentGivenBy.Guardian, invite.GuardianId, now));
            }
        }
        db.ConsentRecords.AddRange(records);
        foreach (var request1 in pending)
        {
            request1.ResolvedUtc = now;
            request1.Approved = decisions[request1.ConsentType];
        }
        invite.RevokedUtc = now; // one decision per link
        await db.SaveChangesAsync(ct);
        var data = await cache.GetAsync(ct);
        await ConsentService.RefreshStepsAsync(db, invite.AthleteId, invite.Athlete.IsMinorOn(data.Today), now, ct);
        cache.Invalidate();
        return TypedResults.Ok(new GuardianViewDto(invite.Athlete.FirstName, data.Club.Name, invite.Guardian!.Name, OnboardingRules.ConsentVersion,
            await ConsentService.ChoicesAsync(db, invite.AthleteId, isMinor: true, now, ct)));
    }

    // ------------------------------------------------------------------ helpers

    private static Task<bool> ActiveAsync(RedlineDbContext db, Link link, ConsentType type, CancellationToken ct) =>
        ConsentService.IsActiveAsync(db, link.Athlete.Id, link.IsMinor, type, link.Now, ct);

    private static Task<bool> MedicalReviewOpenAsync(RedlineDbContext db, int athleteId, CancellationToken ct) =>
        db.HealthScreens.AnyAsync(h => h.AthleteId == athleteId && h.MedicalReviewNeeded && h.MedicalClearedUtc == null, ct);

    /// <summary>A test's value in this request, else the latest completed one on file.</summary>
    private static async Task<double?> LatestValueAsync(RedlineDbContext db, int athleteId, BaselineTestType type, BaselinesUpdateDto request) =>
        request.Tests.FirstOrDefault(t => t.Value is not null && t.Type.Equals(type.ToString(), StringComparison.OrdinalIgnoreCase))?.Value
        ?? await db.BaselineTests.Where(b => b.AthleteId == athleteId && b.TestType == type && b.State == BaselineTestState.Completed)
            .OrderByDescending(b => b.TestedOn).Select(b => b.Value).FirstOrDefaultAsync();

    /// <summary>Done when every test the athlete's consent allows is completed or scheduled (IFT or Yo-Yo counts once).</summary>
    private static async Task<bool> BaselinesDoneAsync(RedlineDbContext db, Link link, CancellationToken ct)
    {
        var latest = await OnboardingRules.LatestConsentsAsync(db, link.Athlete.Id, link.Now, ct);
        var active = Enum.GetValues<ConsentType>().ToDictionary(t => t, t => OnboardingRules.IsActive(latest.GetValueOrDefault(t), link.IsMinor));
        return await OnboardingRules.BaselinesDoneAsync(db, link.Athlete.Id, active, ct);
    }

    private static async Task<OnboardingDto> ViewAsync(Link link, RedlineDbContext db, string? guardianLink, CancellationToken ct)
    {
        var athlete = await db.Athletes.AsNoTracking().FirstAsync(a => a.Id == link.Athlete.Id, ct);
        var progress = await db.OnboardingProgress.AsNoTracking().Where(o => o.AthleteId == athlete.Id).ToDictionaryAsync(o => o.Step, o => o.State, ct);
        var steps = OnboardingRules.Order.ToDictionary(s => s, s => progress.GetValueOrDefault(s, s == OnboardingStep.GuardianConsent && !link.IsMinor ? OnboardingState.NotRequired : OnboardingState.NotStarted));
        var latest = await OnboardingRules.LatestConsentsAsync(db, athlete.Id, link.Now, ct);
        bool Allowed(ConsentType t) => OnboardingRules.IsActive(latest.GetValueOrDefault(t), link.IsMinor);
        var guardian = await db.Guardians.AsNoTracking().Where(g => g.AthleteId == athlete.Id).OrderBy(g => g.Id).FirstOrDefaultAsync(ct);
        var tests = await db.BaselineTests.AsNoTracking().Where(b => b.AthleteId == athlete.Id).ToListAsync(ct);
        var health = await db.HealthScreens.AsNoTracking().Where(h => h.AthleteId == athlete.Id).OrderByDescending(h => h.CompletedUtc).Select(h => (DateTime?)h.CompletedUtc).FirstOrDefaultAsync(ct);
        var vest = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.AthleteId == athlete.Id && d.Type == DeviceType.GpsVest, ct);
        // An under-18's height is the latest growth-tracker measurement (it changes month to month).
        double height = link.IsMinor
            ? await db.GrowthMeasurements.AsNoTracking().Where(g => g.AthleteId == athlete.Id).OrderByDescending(g => g.Date).ThenByDescending(g => g.Id)
                .Select(g => (double?)g.StandingHeightCm).FirstOrDefaultAsync(ct) ?? athlete.HeightCm
            : athlete.HeightCm;

        var baselines = OnboardingRules.Tests.Select(rule =>
        {
            var latestTest = tests.Where(b => b.TestType == rule.Type).OrderByDescending(b => b.State == BaselineTestState.Completed).ThenByDescending(b => b.TestedOn).FirstOrDefault();
            return new BaselineDto(rule.Type.ToString(), rule.Unit, rule.Consent.ToString(), Allowed(rule.Consent), latestTest?.State.ToString(), latestTest?.Value, latestTest?.TestedOn);
        }).ToList();
        var next = OnboardingRules.NextStep(steps);
        return new OnboardingDto(
            athlete.FirstName,
            link.Data.Club.Name,
            athlete.AgeOn(link.Data.Today),
            link.IsMinor,
            OnboardingRules.ConsentVersion,
            [.. steps.Select(s => new StepStateDto(s.Key.ToString(), s.Value.ToString()))],
            next?.ToString(),
            new ConsentStateDto(await ConsentService.ChoicesAsync(db, athlete.Id, link.IsMinor, link.Now, ct),
                guardian is null ? null : new GuardianDto(guardian.Name, guardian.Email, guardian.Relationship), guardianLink),
            new ProfileDto(athlete.Position.ToString(), athlete.PositionLabel, athlete.DateOfBirth, athlete.DominantFoot.ToString(), height, athlete.MassKg),
            Allowed(ConsentType.HealthMedical),
            health,
            baselines,
            Allowed(ConsentType.GpsPerformance),
            vest?.Serial,
            Allowed(ConsentType.HrvWellness),
            athlete.CheckInReminder?.ToString("HH:mm", CultureInfo.InvariantCulture),
            await MedicalReviewOpenAsync(db, athlete.Id, ct),
            link.Data.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static readonly Dictionary<BaselineTestType, CardTest> CardTests = new()
    {
        [BaselineTestType.MaxSpeed] = CardTest.MaxSpeed,
        [BaselineTestType.Sprint10] = CardTest.Sprint10,
        [BaselineTestType.Cmj] = CardTest.Cmj,
        [BaselineTestType.Ift3015] = CardTest.Ift3015,
        [BaselineTestType.YoYoIr1] = CardTest.YoYoIr1,
    };

    /// <summary>The card from the latest completed tests; nothing is rated without GPS &amp; performance consent.</summary>
    private static Task<MintCardDto> CardAsync(Link link, RedlineDbContext db, CancellationToken ct) =>
        CardAsync(db, link.Athlete.Id, link.IsMinor, link.Data.Club.Name, link.Now, ct);

    /// <summary>The Athlete Card from the latest completed tests (also shown in the athlete app).</summary>
    internal static async Task<MintCardDto> CardAsync(RedlineDbContext db, int athleteId, bool isMinor, string clubName, DateTime now, CancellationToken ct)
    {
        var athlete = await db.Athletes.AsNoTracking().FirstAsync(a => a.Id == athleteId, ct);
        bool performance = await ConsentService.IsActiveAsync(db, athleteId, isMinor, ConsentType.GpsPerformance, now, ct);
        var tests = performance
            ? (await db.BaselineTests.AsNoTracking().Where(b => b.AthleteId == athlete.Id && b.State == BaselineTestState.Completed && b.Value != null).ToListAsync(ct))
                .Where(b => CardTests.ContainsKey(b.TestType))
                .GroupBy(b => b.TestType).ToDictionary(g => CardTests[g.Key], g => g.OrderByDescending(b => b.TestedOn).First().Value!.Value)
            : [];
        var card = AthleteCard.Rate(tests);
        bool minted = await db.OnboardingProgress.AnyAsync(o => o.AthleteId == athlete.Id && o.Step == OnboardingStep.CardMint && o.State == OnboardingState.Complete, ct);
        string note = !performance
            ? "Your card needs GPS & performance consent: without it, no test results are used."
            : isMinor
                ? "Compared with senior professional players. You're still growing, so these numbers will move as you develop. Only you and staff see this card."
                : "Compared with senior professional players; each quality shows its reference and source.";
        return new MintCardDto(athlete.FullName, athlete.ShirtNumber, athlete.PositionLabel, clubName, card.Overall,
            [.. card.Qualities.Select(q => new CardQualityDto(q.Quality.ToString(), q.Rating, q.Test?.ToString(), q.Value, q.Reference?.Unit,
                q.Percentile is { } p ? Math.Round(p, 1) : null, q.Reference?.Source, q.Reference?.Verified, q.Missing))],
            note, minted);
    }

    /// <summary>A guardian decides only while the athlete is under 18 (POPIA ss34–35); after that the athlete decides.</summary>
    private static ProblemHttpResult GrownUp(Athlete athlete) =>
        Problem(StatusCodes.Status410Gone, "No longer needed", $"{athlete.FirstName} is 18 now and makes their own privacy choices.");

    private static ProblemHttpResult NoLink() =>
        Problem(StatusCodes.Status404NotFound, "Link not valid", "This link has expired or been replaced. Ask staff for a new one.");

    private static ProblemHttpResult Invalid(string detail) => Problem(StatusCodes.Status400BadRequest, "Please check your answers", detail);

    private static ProblemHttpResult Problem(int status, string title, string detail) => TypedResults.Problem(detail, statusCode: status, title: title);
}
