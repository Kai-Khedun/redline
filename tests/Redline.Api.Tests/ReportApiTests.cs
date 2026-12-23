using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Api.Onboarding;
using Redline.Domain;

namespace Redline.Api.Tests;

/// <summary>
/// Phase 6: the weekly report (brief §4.9) per role, the athlete's own return-to-play view, and consent at 18.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ReportApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Hop = "HeadOfPerformance";
    private const string Coach = "Coach";

    private async Task<WeeklyReportDto> Report(string role, string? week = null)
    {
        var response = await api.Client(role).GetAsync($"/api/reports/weekly{(week is null ? "" : $"?week={week}")}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WeeklyReportDto>())!;
    }

    [Fact]
    public async Task The_report_is_for_staff_and_the_coach_copy_has_no_health_data()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Athlete", api.Id("Sipho Ndlovu")).GetAsync("/api/reports/weekly")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).GetAsync("/api/reports/weekly?week=last-week")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).GetAsync("/api/reports/weekly?week=2027-01-04")).StatusCode); // after today

        var hop = await Report(Hop);
        Assert.Equal((new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 9), true), (hop.WeekStart, hop.WeekEnd, hop.IsPartial));
        Assert.NotNull(hop.Rtp);
        Assert.Contains(hop.Rtp!, c => c.Name == "Liam Petersen");
        Assert.Contains(hop.Players, p => p.Name == "Dylan September" && p.CheckInState == "NotConsented");

        // The Coach: no check-ins, no RTP, no rater counts, and nothing in the raw JSON says who declined (rule 17, 24).
        string raw = await api.Client(Coach).GetStringAsync("/api/reports/weekly");
        Assert.DoesNotContain("NotConsented", raw);
        var coach = (await api.Client(Coach).GetFromJsonAsync<WeeklyReportDto>("/api/reports/weekly"))!;
        Assert.False(coach.ShowsHealth);
        Assert.Null(coach.Rtp);
        Assert.All(coach.Players, p => Assert.Null(p.CheckIns));
        Assert.All(coach.Days.SelectMany(d => d.Sessions), s => Assert.Null(s.Rated));
    }

    [Fact]
    public async Task Load_in_the_report_is_the_same_daily_load_as_player_360()
    {
        int sipho = api.Id("Sipho Ndlovu");
        var report = await Report(Hop, "2026-11-30");
        Assert.Equal((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6), false), (report.WeekStart, report.WeekEnd, report.IsPartial));
        var row = report.Players.Single(p => p.AthleteId == sipho);

        var load = (await api.Client(Hop).GetFromJsonAsync<LoadViewDto>($"/api/athletes/{sipho}/load"))!;
        double week = load.Days.Where(d => d.Date >= report.WeekStart && d.Date <= report.WeekEnd).Sum(d => d.LoadAu);
        Assert.Equal(Math.Round(week), row.WeekLoadAu);
        Assert.Equal(7, row.Statuses.Count);
        Assert.Null(row.AvailabilityNow);                                          // a past week has no "today"
        Assert.True(row.HsrSessions <= row.HsrSessionsExpected);

        // Kayden joined on 27 Nov, part-way through the week before: no misleading last-week comparison.
        Assert.Null(report.Players.Single(p => p.Name == "Kayden Moodley").PreviousWeekLoadAu);
    }

    [Fact]
    public async Task Players_out_injured_are_not_assessed_and_modified_training_days_are()
    {
        var report = await Report(Hop);
        var mandla = report.Players.Single(p => p.Name == "Mandla Mahlangu");    // rehab since 2 Dec: out
        Assert.Equal(["NotAssessed", "NotAssessed", "NotAssessed"], mandla.Statuses.Take(3));
        var liam = report.Players.Single(p => p.Name == "Liam Petersen");        // return to sport since 26 Nov: training
        Assert.DoesNotContain("NotAssessed", liam.Statuses.Take(3));
        Assert.Equal(("Modified", "Unavailable"), (liam.AvailabilityNow, mandla.AvailabilityNow)); // today's availability, as on the Command Centre
        Assert.All(report.Players, p => Assert.Equal("", p.Statuses[6]));        // Sunday hasn't happened yet

        // Reading RTP detail in the report is audited per athlete.
        await using var db = api.NewDb();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity == "WeeklyReport:RtpCase" && a.EntityId == api.Id("Mandla Mahlangu").ToString()));
    }

    [Fact]
    public async Task An_athlete_sees_their_own_return_to_play_without_clinical_notes()
    {
        var liam = (await api.Client("Athlete", api.Id("Liam Petersen")).GetFromJsonAsync<MeDto>("/api/me"))!;
        Assert.NotNull(liam.Rtp);
        Assert.Equal(("ReturnToSport", "Full training", "Available"), (liam.Rtp!.Stage, liam.Rtp.StageTitle, liam.Rtp.DataAvailability));
        Assert.Contains(liam.Rtp.Guides, g => g.Title == "Fastest recent run" && g.ValuePct == 93 && g.Reached == true);
        string raw = await api.Client("Athlete", api.Id("Liam Petersen")).GetStringAsync("/api/me");
        Assert.DoesNotContain("imaging", raw, StringComparison.OrdinalIgnoreCase);

        var thabo = (await api.Client("Athlete", api.Id("Thabo Mkhize")).GetFromJsonAsync<MeDto>("/api/me"))!;
        Assert.Null(thabo.Rtp);
    }

    [Fact]
    public async Task At_18_a_guardians_yes_stops_counting_until_the_athlete_chooses()
    {
        int kayden = api.Id("Kayden Moodley");
        string guardianToken;
        await using (var db = api.NewDb())
        {
            var guardian = await db.Guardians.FirstAsync(g => g.AthleteId == kayden);
            (guardianToken, _) = await InviteTokens.IssueAsync(db, kayden, InviteKind.Guardian, guardian.Id, DateTime.UtcNow, CancellationToken.None);
            await db.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.OK, (await api.Anonymous().GetAsync($"/api/guardian/{guardianToken}")).StatusCode);

            // Make him 18 (his real birthday is 14 May 2027).
            var athlete = await db.Athletes.SingleAsync(a => a.Id == kayden);
            athlete.DateOfBirth = new DateOnly(2008, 5, 14);
            await db.SaveChangesAsync();
        }
        api.InvalidateCache();

        var centre = (await api.Client("Athlete", kayden).GetFromJsonAsync<ConsentCentreDto>("/api/me/consent"))!;
        Assert.True(centre.TurnedEighteen);
        Assert.False(centre.IsMinor);
        Assert.All(centre.Choices, c => Assert.False(c.Granted));
        Assert.Equal("NotAvailable", (await api.Client(Coach).GetFromJsonAsync<AthleteSummaryDto>($"/api/athletes/{kayden}/summary"))!.Domains
            .Single(d => d.Domain == "Wellness").Availability);
        Assert.Equal(HttpStatusCode.Gone, (await api.Anonymous().GetAsync($"/api/guardian/{guardianToken}")).StatusCode);

        // His own "yes" counts at once.
        var choices = Enum.GetNames<ConsentType>().ToDictionary(t => t, t => t is "HrvWellness" or "GpsPerformance");
        var saved = await api.Client("Athlete", kayden).PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(choices, null));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var after = (await saved.Content.ReadFromJsonAsync<ConsentCentreDto>())!;
        Assert.False(after.TurnedEighteen);
        Assert.True(after.Choices.Single(c => c.Type == "HrvWellness").Granted);
        Assert.Equal("Self", after.Choices.Single(c => c.Type == "HrvWellness").GivenBy);
    }
}
