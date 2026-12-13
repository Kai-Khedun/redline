using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Domain;

namespace Redline.Api.Tests;

/// <summary>
/// The athlete app (brief §4.6): own data only, each write behind the consent that covers it, and the Consent Centre
/// using the same rules as onboarding. Each test works on a different athlete.
/// </summary>
public sealed class MeApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private HttpClient As(string athlete) => api.Client("Athlete", api.Id(athlete));

    private static Dictionary<string, bool> Choices(ConsentCentreDto centre, string flip, bool to) =>
        centre.Choices.ToDictionary(c => c.Type, c => c.Type == flip ? to : c.Granted);

    [Fact]
    public async Task Only_the_athlete_role_uses_the_athlete_app()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Physio").PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(3, 3, 3, 3, 3, null, null, null))).StatusCode);

        var me = (await As("Sipho Ndlovu").GetFromJsonAsync<MeDto>("/api/me"))!;
        Assert.Equal("Sipho", me.FirstName);
        Assert.Equal(7, me.Week.Days.Count);
        Assert.Equal(me.Today, me.Week.Days[^1].Date);
    }

    [Fact]
    public async Task A_check_in_is_saved_for_today_and_can_be_changed()
    {
        var client = As("Ruan Steyn");
        var response = await client.PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(2, 4, 3, 5, 4, 7.5, 61.2, 52));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeDto>())!;
        Assert.Equal(new CheckInDto(2, 4, 3, 5, 4, 7.5, 61.2, 52), me.CheckIn);
        Assert.Equal(3.6, me.Week.Days[^1].WellnessMean); // (2+4+3+5+4)/5
        Assert.Equal(1, me.Week.CheckIns - me.Week.Days.Take(6).Count(d => d.WellnessMean is not null));

        // A second check-in the same day replaces the first (one entry per day).
        me = (await (await client.PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(4, 4, 4, 4, 4, null, null, null))).Content.ReadFromJsonAsync<MeDto>())!;
        Assert.Equal(4, me.CheckIn!.Fatigue);
        Assert.Equal(61.2, me.CheckIn.RmssdMs); // HRV given earlier stays

        // Staff see the new answers (the cache is dropped on every write).
        var wellness = (await api.Client("Physio").GetFromJsonAsync<WellnessViewDto>($"/api/athletes/{api.Id("Ruan Steyn")}/wellness"))!;
        Assert.Equal("Available", wellness.Availability);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(0, 3, 3, 3, 3, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(3, 3, 3, 3, 3, null, 900, null))).StatusCode);

        // Resting HR alone updates today's HRV reading (it exists now) rather than being dropped.
        me = (await (await client.PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(4, 4, 4, 4, 4, null, null, 49))).Content.ReadFromJsonAsync<MeDto>())!;
        Assert.Equal((61.2, 49), (me.CheckIn!.RmssdMs!.Value, me.CheckIn.RestingHr!.Value));
    }

    [Fact]
    public async Task Sessions_from_today_and_yesterday_can_be_rated()
    {
        var client = As("Siya Gumede");
        var me = (await client.GetFromJsonAsync<MeDto>("/api/me"))!;
        Assert.NotEmpty(me.Sessions);
        Assert.All(me.Sessions, s => Assert.True(s.Date >= me.Today.AddDays(-1) && s.Date <= me.Today));
        var session = me.Sessions[0];

        me = (await (await client.PostAsJsonAsync("/api/checkins/rpe", new RpeDto(session.SessionId, 7))).Content.ReadFromJsonAsync<MeDto>())!;
        Assert.Equal(7, me.Sessions.Single(s => s.SessionId == session.SessionId).Rpe);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/checkins/rpe", new RpeDto(session.SessionId, 11))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/checkins/rpe", new RpeDto(-1, 5))).StatusCode);
    }

    [Fact]
    public async Task Withdrawing_wellness_consent_in_the_consent_centre_stops_the_check_in_at_once()
    {
        var client = As("Lwazi Zulu");
        var centre = (await client.GetFromJsonAsync<ConsentCentreDto>("/api/me/consent"))!;
        Assert.False(centre.IsMinor);
        Assert.True(centre.Choices.Single(c => c.Type == "HrvWellness").Granted);
        int historyBefore = centre.History.Count;

        var response = await client.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(Choices(centre, "HrvWellness", false), null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        centre = (await response.Content.ReadFromJsonAsync<ConsentCentreDto>())!;
        Assert.False(centre.Choices.Single(c => c.Type == "HrvWellness").Granted);
        Assert.Equal(historyBefore + 1, centre.History.Count);
        Assert.Equal(("HrvWellness", false, "Self"), (centre.History[0].Type, centre.History[0].Granted, centre.History[0].GivenBy));

        var me = (await client.GetFromJsonAsync<MeDto>("/api/me"))!;
        Assert.False(me.WellnessAllowed);
        Assert.Null(me.CheckIn);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/checkins/wellness", new CheckInDto(3, 3, 3, 3, 3, null, null, null))).StatusCode);
        var staff = (await api.Client("HeadOfPerformance").GetFromJsonAsync<WellnessViewDto>($"/api/athletes/{api.Id("Lwazi Zulu")}/wellness"))!;
        Assert.Equal("NotConsented", staff.Availability);

        // Switching it back on is the athlete's own choice for an adult: effective at once.
        centre = (await (await client.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(Choices(centre, "HrvWellness", true), null))).Content.ReadFromJsonAsync<ConsentCentreDto>())!;
        Assert.True(centre.Choices.Single(c => c.Type == "HrvWellness").Granted);
    }

    [Fact]
    public async Task A_finished_onboarding_step_stays_finished_when_a_minor_withdraws_and_asks_again()
    {
        // Review: withdrawing, then asking again, must not undo steps already done.
        int kayden = api.Id("Kayden Moodley");
        async Task<HashSet<OnboardingStep>> Done()
        {
            await using var db = api.NewDb();
            return [.. await db.OnboardingProgress.Where(o => o.AthleteId == kayden && o.State == OnboardingState.Complete).Select(o => o.Step).ToListAsync()];
        }
        var before = await Done();
        Assert.Contains(OnboardingStep.DevicePairing, before);

        var client = As("Kayden Moodley");
        var centre = (await client.GetFromJsonAsync<ConsentCentreDto>("/api/me/consent"))!;
        centre = (await (await client.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(Choices(centre, "GpsPerformance", false), null))).Content.ReadFromJsonAsync<ConsentCentreDto>())!;
        centre = (await (await client.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(Choices(centre, "GpsPerformance", true), null))).Content.ReadFromJsonAsync<ConsentCentreDto>())!;
        Assert.True(centre.Choices.Single(c => c.Type == "GpsPerformance").Pending);

        // Everything done before is still done; only the guardian step is open again (it waits for the new request).
        before.Remove(OnboardingStep.GuardianConsent);
        Assert.Subset(await Done(), before);
    }

    [Fact]
    public async Task A_minor_switching_something_on_in_the_consent_centre_waits_for_the_guardian()
    {
        var client = As("Kayden Moodley");
        var centre = (await client.GetFromJsonAsync<ConsentCentreDto>("/api/me/consent"))!;
        Assert.True(centre.IsMinor);
        Assert.NotNull(centre.Guardian);
        Assert.False(centre.Choices.Single(c => c.Type == "Research").Granted);

        centre = (await (await client.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(Choices(centre, "Research", true), null))).Content.ReadFromJsonAsync<ConsentCentreDto>())!;
        var research = centre.Choices.Single(c => c.Type == "Research");
        Assert.False(research.Granted);
        Assert.True(research.Pending);
        Assert.StartsWith("/guardian/", centre.GuardianLink);
    }
}
