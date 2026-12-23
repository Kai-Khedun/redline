using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Domain;

namespace Redline.Api.Tests;

/// <summary>
/// Onboarding (brief §4.5): magic links, consent with the guardian rule, and every step's server-side checks.
/// Each test works on a different athlete, so the order they run in doesn't matter.
/// </summary>
public sealed class OnboardingApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Hop = "HeadOfPerformance";

    private static readonly string[] Types = ["GpsPerformance", "HealthMedical", "HrvWellness", "ExternalSharing", "Research"];

    private async Task<string> InviteToken(string athlete)
    {
        var response = await api.Client(Hop).PostAsJsonAsync("/api/onboarding/invite", new CreateInviteDto(api.Id(athlete)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var link = (await response.Content.ReadFromJsonAsync<InviteLinkDto>())!;
        Assert.StartsWith("/join/", link.Link);
        return link.Link["/join/".Length..];
    }

    private HttpClient Anonymous() => api.Anonymous();

    private async Task<OnboardingDto> State(string token) => (await Anonymous().GetFromJsonAsync<OnboardingDto>($"/api/onboarding/{token}"))!;

    private async Task<HttpResponseMessage> Post(string token, string step, object body) =>
        await Anonymous().PostAsJsonAsync($"/api/onboarding/{token}/{step}", body);

    private static Dictionary<string, bool> Choices(OnboardingDto state, string? flip = null, bool? to = null) =>
        state.Consent.Choices.ToDictionary(c => c.Type, c => c.Type == flip ? to!.Value : c.Granted);

    [Fact]
    public async Task Links_are_for_the_head_of_performance_and_a_new_link_replaces_the_old()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").PostAsJsonAsync("/api/onboarding/invite", new CreateInviteDto(api.Id("Kayden Moodley")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync("/api/onboarding/not-a-real-token")).StatusCode);

        string first = await InviteToken("Musa Ntuli");
        Assert.Equal("Musa", (await State(first)).FirstName);
        string second = await InviteToken("Musa Ntuli");
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/api/onboarding/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().GetAsync($"/api/onboarding/{second}")).StatusCode);

        await using var db = api.NewDb();
        Assert.DoesNotContain(await db.OnboardingInvites.Select(i => i.TokenHash).ToListAsync(), h => h == second); // only the hash is stored
    }

    [Fact]
    public async Task An_adult_withdrawing_hrv_and_wellness_consent_disappears_from_staff_views_at_once()
    {
        // Brief §4.5 AC: withdrawing consent hides that athlete's wellness/HRV from all staff views immediately.
        int thabo = api.Id("Thabo Mkhize");
        Assert.Equal("Available", (await api.Client(Hop).GetFromJsonAsync<WellnessViewDto>($"/api/athletes/{thabo}/wellness"))!.Availability);

        string token = await InviteToken("Thabo Mkhize");
        var state = await State(token);
        Assert.False(state.IsMinor);
        Assert.Equal(HttpStatusCode.OK, (await Post(token, "consent", new ConsentChoicesDto(Choices(state, "HrvWellness", false), null))).StatusCode);

        Assert.Equal("NotConsented", (await api.Client(Hop).GetFromJsonAsync<WellnessViewDto>($"/api/athletes/{thabo}/wellness"))!.Availability);
        Assert.Equal("NotConsented", (await api.Client(Hop).GetFromJsonAsync<HrvViewDto>($"/api/athletes/{thabo}/hrv"))!.Availability);

        await using (var db = api.NewDb())
        {
            var latest = await db.ConsentRecords.Where(c => c.AthleteId == thabo && c.ConsentType == ConsentType.HrvWellness).OrderBy(c => c.TimestampUtc).LastAsync();
            Assert.False(latest.Granted);
            Assert.Equal(ConsentGivenBy.Self, latest.GivenBy);
            Assert.Equal("2026.2", latest.Version);
        }

        // Giving it again brings the data back.
        state = await State(token);
        await Post(token, "consent", new ConsentChoicesDto(Choices(state, "HrvWellness", true), null));
        Assert.Equal("Available", (await api.Client(Hop).GetFromJsonAsync<WellnessViewDto>($"/api/athletes/{thabo}/wellness"))!.Availability);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "consent", new ConsentChoicesDto(new Dictionary<string, bool> { ["Research"] = true }, null))).StatusCode);
    }

    [Fact]
    public async Task An_under_18_asking_for_a_consent_waits_for_the_guardian_and_a_withdrawal_does_not()
    {
        int kayden = api.Id("Kayden Moodley");
        string token = await InviteToken("Kayden Moodley");
        var state = await State(token);
        Assert.True(state.IsMinor);
        Assert.False(state.Consent.Choices.Single(c => c.Type == "Research").Granted);
        Assert.Equal("Nadia Moodley", state.Consent.Guardian!.Name);

        // Kayden switches research on: nothing is granted yet, a request waits for the guardian.
        var response = await Post(token, "consent", new ConsentChoicesDto(Choices(state, "Research", true), null));
        var after = (await response.Content.ReadFromJsonAsync<OnboardingDto>())!;
        var research = after.Consent.Choices.Single(c => c.Type == "Research");
        Assert.False(research.Granted);
        Assert.True(research.Pending);
        Assert.Equal("WaitingForGuardian", after.Steps.Single(s => s.Step == "GuardianConsent").State);
        string guardianLink = Assert.IsType<string>(after.Consent.GuardianLink);
        string guardianToken = guardianLink["/guardian/".Length..];

        // The athlete's own link can't be used as a guardian link.
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/api/guardian/{token}")).StatusCode);

        // The guardian confirms with their own link: a guardian consent record, and the link is used up.
        var view = (await Anonymous().GetFromJsonAsync<GuardianViewDto>($"/api/guardian/{guardianToken}"))!;
        Assert.Equal("Kayden", view.AthleteFirstName);
        Assert.True(view.Choices.Single(c => c.Type == "Research").Pending);

        // Review: the guardian confirms or refuses what Kayden asked for; they can't switch on what he said no to.
        Assert.False(view.Choices.Single(c => c.Type == "ExternalSharing").Granted);
        var overreach = view.Choices.ToDictionary(c => c.Type, c => c.Type is "Research" or "ExternalSharing" || c.Granted);
        Assert.Equal(HttpStatusCode.BadRequest, (await Anonymous().PostAsJsonAsync($"/api/guardian/{guardianToken}/consent", new GuardianDecisionDto(overreach))).StatusCode);

        var decision = view.Choices.ToDictionary(c => c.Type, c => c.Type == "Research" || c.Granted);
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().PostAsJsonAsync($"/api/guardian/{guardianToken}/consent", new GuardianDecisionDto(decision))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().PostAsJsonAsync($"/api/guardian/{guardianToken}/consent", new GuardianDecisionDto(decision))).StatusCode);

        await using (var db = api.NewDb())
        {
            var latest = await db.ConsentRecords.Where(c => c.AthleteId == kayden && c.ConsentType == ConsentType.Research).OrderBy(c => c.TimestampUtc).LastAsync();
            Assert.True(latest.Granted);
            Assert.Equal(ConsentGivenBy.Guardian, latest.GivenBy);
            Assert.NotNull(latest.GuardianId);
            Assert.False(await db.ConsentRequests.AnyAsync(r => r.AthleteId == kayden && r.ResolvedUtc == null));
        }

        // Switching it off again needs no guardian: it takes effect at once.
        state = await State(token);
        Assert.True(state.Consent.Choices.Single(c => c.Type == "Research").Granted);
        var off = (await (await Post(token, "consent", new ConsentChoicesDto(Choices(state, "Research", false), null))).Content.ReadFromJsonAsync<OnboardingDto>())!;
        Assert.False(off.Consent.Choices.Single(c => c.Type == "Research").Granted);
        Assert.Null(off.Consent.GuardianLink);
    }

    [Fact]
    public async Task Kayden_finishes_his_baselines_and_mints_his_card()
    {
        string token = await InviteToken("Kayden Moodley");
        var state = await State(token);
        Assert.Equal("BaselineTests", state.NextStep);
        Assert.Equal("Scheduled", state.Baselines.Single(b => b.Type == "Ift3015").State);

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "baselines", new BaselinesUpdateDto([new("Ift3015", 40, null)], null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "baselines", new BaselinesUpdateDto([new("Ift3015", 19.3, null)], null))).StatusCode); // not a stage
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "baselines", new BaselinesUpdateDto([new("Ift3015", 19, DateOnly.FromDateTime(DateTime.UtcNow))], null))).StatusCode);

        var done = (await (await Post(token, "baselines", new BaselinesUpdateDto([new("Ift3015", 19.5, null)], 179.3))).Content.ReadFromJsonAsync<OnboardingDto>())!;
        Assert.Equal("Completed", done.Baselines.Single(b => b.Type == "Ift3015").State);
        Assert.Equal("Complete", done.Steps.Single(s => s.Step == "BaselineTests").State);
        Assert.Equal("CardMint", done.NextStep);

        var card = (await Anonymous().GetFromJsonAsync<MintCardDto>($"/api/onboarding/{token}/card"))!;
        Assert.NotNull(card.Overall);
        Assert.Equal(6, card.Qualities.Count);
        Assert.Null(card.Qualities.Single(q => q.Quality == "Robustness").Rating);
        Assert.Contains("still growing", card.ReferenceNote);
        Assert.False(card.Minted);

        // Before the card is minted there is no login to set up yet.
        var early = await Anonymous().PostAsJsonAsync($"/api/onboarding/{token}/account", new CreateAccountRequestDto("kayden@example.org", "a long enough passphrase"));
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        var minted = (await (await Anonymous().PostAsync($"/api/onboarding/{token}/card", null)).Content.ReadFromJsonAsync<MintCardDto>())!;
        Assert.True(minted.Minted);
        Assert.Null((await State(token)).NextStep);

        // Last step: his own login. Short passwords are refused; one account per athlete.
        var shortPassword = await Anonymous().PostAsJsonAsync($"/api/onboarding/{token}/account", new CreateAccountRequestDto("kayden@example.org", "short"));
        Assert.Equal(HttpStatusCode.BadRequest, shortPassword.StatusCode);
        var created = await Anonymous().PostAsJsonAsync($"/api/onboarding/{token}/account", new CreateAccountRequestDto("kayden@example.org", "a long enough passphrase"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var session = (await created.Content.ReadFromJsonAsync<AuthSessionDto>())!;
        Assert.Equal(("Athlete", (int?)api.Id("Kayden Moodley"), false), (session.Role, session.AthleteId, session.IsDemo));
        var again = await Anonymous().PostAsJsonAsync($"/api/onboarding/{token}/account", new CreateAccountRequestDto("kayden2@example.org", "a long enough passphrase"));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // He can now sign in with it, and the token opens his own app (and nobody else's data).
        var login = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequestDto("KAYDEN@example.org", "a long enough passphrase"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var signedIn = Anonymous();
        signedIn.DefaultRequestHeaders.Authorization = new("Bearer", (await login.Content.ReadFromJsonAsync<AuthSessionDto>())!.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.GetAsync($"/api/athletes/{api.Id("Sipho Ndlovu")}/summary")).StatusCode);

        await using var db = api.NewDb();
        Assert.True(await db.GrowthMeasurements.AnyAsync(g => g.AthleteId == api.Id("Kayden Moodley") && g.StandingHeightCm == 179.3 && g.Source == "Onboarding"));
    }

    [Fact]
    public async Task The_health_screen_needs_health_consent_and_is_audited()
    {
        string token = await InviteToken("Bongani Mthembu");
        var screen = new HealthScreenDto(
            new Dictionary<string, bool> { ["current-pain"] = false, ["cardiac-symptoms"] = false, ["medication"] = true },
            [new ReportedInjuryDto("hamstring", "Left", 2024, "Muscle")]);
        Assert.Equal(HttpStatusCode.OK, (await Post(token, "health", screen)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "health", screen with { Injuries = [new ReportedInjuryDto("tail", "Left", 2024, "Muscle")] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "health", screen with { Answers = new Dictionary<string, bool> { ["favourite-colour"] = true } })).StatusCode);

        await using (var db = api.NewDb())
        {
            int id = api.Id("Bongani Mthembu");
            var stored = await db.HealthScreens.Include(h => h.PreviousInjuries).SingleAsync(h => h.AthleteId == id);
            Assert.Equal("hamstring", stored.PreviousInjuries.Single().BodyRegion);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity == "HealthScreen" && a.EntityId == id.ToString() && a.Action == "Write"));
        }

        // Without health consent the screen is refused.
        var state = await State(token);
        await Post(token, "consent", new ConsentChoicesDto(Choices(state, "HealthMedical", false), null));
        Assert.Equal(HttpStatusCode.Conflict, (await Post(token, "health", screen)).StatusCode);
        Assert.Equal("Complete", (await State(token)).Steps.Single(s => s.Step == "HealthScreen").State); // done before the withdrawal stays done
    }

    [Fact]
    public async Task Device_pairing_profile_and_check_in_setup_validate_their_input()
    {
        string token = await InviteToken("Lunga Cele");
        await using (var db = api.NewDb())
        {
            var free = await db.Devices.Where(d => d.AthleteId == null && d.Type == DeviceType.GpsVest).Select(d => d.Serial).FirstAsync();
            var taken = await db.Devices.Where(d => d.AthleteId != null && d.AthleteId != api.Id("Lunga Cele")).Select(d => d.Serial).FirstAsync();
            Assert.Equal(HttpStatusCode.NotFound, (await Post(token, "device", new DevicePairDto("NOPE-123"))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Post(token, "device", new DevicePairDto(taken))).StatusCode);
            var paired = (await (await Post(token, "device", new DevicePairDto(free.ToLowerInvariant()))).Content.ReadFromJsonAsync<OnboardingDto>())!;
            Assert.Equal(free, paired.DeviceSerial);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "checkin", new CheckInSetupDto("7.30"))).StatusCode);
        Assert.Equal("07:30", (await (await Post(token, "checkin", new CheckInSetupDto("07:30"))).Content.ReadFromJsonAsync<OnboardingDto>())!.CheckInReminder);

        var profile = new ProfileUpdateDto("W", (await State(token)).Profile.DateOfBirth, "Left", 172, 67);
        Assert.Equal(HttpStatusCode.OK, (await Post(token, "profile", profile)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "profile", profile with { HeightCm = 260 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "profile", profile with { Position = "Striker" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "profile", profile with { DateOfBirth = new DateOnly(2018, 1, 1) })).StatusCode);
    }

    [Fact]
    public async Task A_minor_cannot_change_his_date_of_birth_and_his_own_yes_never_counts()
    {
        // Review: the date of birth decides the guardian rule, so it comes from registration only.
        string token = await InviteToken("Kayden Moodley");
        var state = await State(token);
        Assert.True(state.IsMinor);
        var profile = new ProfileUpdateDto(state.Profile.Position, new DateOnly(2003, 8, 5), state.Profile.DominantFoot, 179, 70);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "profile", profile)).StatusCode);
        Assert.True((await State(token)).IsMinor);

        // Defence in depth: even a "yes" stored as his own (not his guardian's) is not an active consent.
        int kayden = api.Id("Kayden Moodley");
        await using (var db = api.NewDb())
        {
            db.ConsentRecords.Add(new ConsentRecord
            {
                AthleteId = kayden, ConsentType = ConsentType.ExternalSharing, Granted = true, Version = "2026.1",
                TimestampUtc = DateTime.UtcNow.AddSeconds(-1), GivenBy = ConsentGivenBy.Self,
            });
            await db.SaveChangesAsync();
        }
        Assert.False((await State(token)).Consent.Choices.Single(c => c.Type == "ExternalSharing").Granted);
    }

    [Fact]
    public async Task A_heart_yes_reaches_the_medical_team_only_and_holds_maximal_tests_until_a_doctor_clears_him()
    {
        string token = await InviteToken("Ayanda Dlamini");
        var state = await State(token);
        var all = state.Consent.Choices.ToDictionary(c => c.Type, c => c.Granted || c.Type is "HealthMedical" or "GpsPerformance");
        await Post(token, "consent", new ConsentChoicesDto(all, null));
        int ayanda = api.Id("Ayanda Dlamini");

        var screen = new HealthScreenDto(new Dictionary<string, bool> { ["cardiac-symptoms"] = false, ["family-cardiac"] = true, ["heart-told"] = false }, []);
        var after = (await (await Post(token, "health", screen)).Content.ReadFromJsonAsync<OnboardingDto>())!;
        Assert.True(after.MedicalReviewOpen);

        // The medical team sees it; the Head of Performance sees only "done", the coach nothing.
        var physio = api.Client("Physio");
        Assert.Equal("Needed", (await physio.GetFromJsonAsync<List<TrackerRowDto>>("/api/onboarding/tracker"))!.Single(r => r.AthleteId == ayanda).MedicalReview);
        var hopRow = (await api.Client(Hop).GetFromJsonAsync<List<TrackerRowDto>>("/api/onboarding/tracker"))!.Single(r => r.AthleteId == ayanda);
        Assert.Null(hopRow.MedicalReview);
        Assert.Equal("Complete", hopRow.Steps.Single(s => s.Step == "HealthScreen").State);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client(Hop).GetAsync($"/api/onboarding/health-screen/{ayanda}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").GetAsync($"/api/onboarding/health-screen/{ayanda}")).StatusCode);
        var view = (await physio.GetFromJsonAsync<HealthScreenViewDto>($"/api/onboarding/health-screen/{ayanda}"))!;
        Assert.Equal("Needed", view.MedicalReview);
        Assert.True(view.Answers.Single(a => a.Question == "family-cardiac") is { Answer: true, Cardiac: true });

        // Maximal tests wait (they can be scheduled); a jump is fine; a new screen saying "no" doesn't close the review.
        var sprint = new BaselinesUpdateDto([new("Sprint10", 1.75, null)], null);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(token, "baselines", sprint)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(token, "baselines", new BaselinesUpdateDto([new("Sprint10", null, new DateOnly(2026, 12, 20))], null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(token, "baselines", new BaselinesUpdateDto([new("Cmj", 38.5, null)], null))).StatusCode);
        await Post(token, "health", screen with { Answers = new Dictionary<string, bool> { ["family-cardiac"] = false } });
        Assert.Equal(HttpStatusCode.Conflict, (await Post(token, "baselines", sprint)).StatusCode);

        // Only the medical team records the doctor's clearance; then maximal tests open again.
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client(Hop).PostAsync($"/api/onboarding/health-screen/{ayanda}/clear", null)).StatusCode);
        var cleared = (await (await physio.PostAsync($"/api/onboarding/health-screen/{ayanda}/clear", null)).Content.ReadFromJsonAsync<HealthScreenViewDto>())!;
        Assert.Equal("Cleared", cleared.MedicalReview);
        Assert.Equal(HttpStatusCode.OK, (await Post(token, "baselines", sprint)).StatusCode);

        // A 30 m time must be at least 2 s longer than the 10 m time it includes.
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(token, "baselines", new BaselinesUpdateDto([new("Sprint30", 3.7, null)], null))).StatusCode);
        await using var db = api.NewDb();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity == "MedicalClearance" && a.EntityId == ayanda.ToString()));
    }

    [Fact]
    public async Task Steps_skipped_because_consent_is_off_look_done_to_staff_and_the_check_in_needs_wellness_consent()
    {
        // Review rule 17: the tracker must not tell staff who said no.
        string token = await InviteToken("Siya Gumede");
        var state = await State(token);
        var none = state.Consent.Choices.ToDictionary(c => c.Type, _ => false);
        var after = (await (await Post(token, "consent", new ConsentChoicesDto(none, null))).Content.ReadFromJsonAsync<OnboardingDto>())!;
        Assert.False(after.WellnessAllowed);
        Assert.Contains(after.Steps.Single(s => s.Step == "CheckinSetup").State, new[] { "NotRequired", "Complete" }); // skipped, or done before
        Assert.Equal(HttpStatusCode.Conflict, (await Post(token, "checkin", new CheckInSetupDto("07:30"))).StatusCode);

        var rows = (await api.Client(Hop).GetFromJsonAsync<List<TrackerRowDto>>("/api/onboarding/tracker"))!;
        Assert.All(rows.SelectMany(r => r.Steps).Where(s => s.Step != "GuardianConsent"), s => Assert.NotEqual("NotRequired", s.State));
        var siya = rows.Single(r => r.AthleteId == api.Id("Siya Gumede"));
        Assert.Equal("Complete", siya.Steps.Single(s => s.Step == "CheckinSetup").State);
        Assert.Equal("Complete", siya.Steps.Single(s => s.Step == "DevicePairing").State);
    }

    [Fact]
    public async Task The_tracker_shows_what_is_missing_and_is_not_for_the_coach()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").GetAsync("/api/onboarding/tracker")).StatusCode);
        var rows = (await api.Client(Hop).GetFromJsonAsync<List<TrackerRowDto>>("/api/onboarding/tracker"))!;
        Assert.Equal(25, rows.Count);
        var kayden = rows.Single(r => r.Name == "Kayden Moodley");
        Assert.True(kayden.IsMinor);
        Assert.Equal(9, kayden.Steps.Count);
        Assert.Contains(rows, r => r.Complete);
    }
}
