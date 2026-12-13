using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>The Data Trust panel (brief §4.8).</summary>
public sealed class DataTrustApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Data_trust_is_for_the_head_of_performance_and_medical_staff_and_its_shares_add_up()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").GetAsync("/api/data-trust")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Athlete", api.Id("Sipho Ndlovu")).GetAsync("/api/data-trust")).StatusCode);

        var trust = (await api.Client("HeadOfPerformance").GetFromJsonAsync<DataTrustDto>("/api/data-trust"))!;
        Assert.Equal(25, trust.Athletes.Count);
        Assert.Equal(28, trust.WindowDays);
        Assert.InRange(trust.SquadScore!.Value, 0, 100);
        Assert.Equal(80, trust.LowCutoffPct);
        Assert.Contains(trust.Athletes, a => a.GpsIssues.Any(i => i.Quality == "Poor"));   // the seed has signal dropouts

        // Sipho's check-in share, recomputed from the database: entries in the 28-day window ÷ 28 days.
        var sipho = trust.Athletes.Single(a => a.Name == "Sipho Ndlovu");
        await using (var db = api.NewDb())
        {
            int id = api.Id("Sipho Ndlovu");
            int entries = await db.WellnessEntries.CountAsync(w => w.AthleteId == id && w.Date >= trust.From && w.Date <= trust.To);
            Assert.Equal((entries, 28), (sipho.CheckIns.Done, sipho.CheckIns.Expected));
            Assert.Equal(Math.Round(Math.Min(entries, 28) / 28.0 * 100), sipho.CheckIns.Pct);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity == "DataTrust"));
        }

        // Shares that don't apply are said to be off (these roles may see that), never counted as 0 %.
        var dylan = trust.Athletes.Single(a => a.Name == "Dylan September");
        Assert.Equal(("NotConsented", (double?)null), (dylan.CheckIns.State, dylan.CheckIns.Pct));
        Assert.Contains(dylan.Suppressed, s => s.Metric == "Wellness" && s.State == "NotConsented");

        // The list starts with the least trustworthy data.
        var scores = trust.Athletes.Where(a => a.Score is not null).Select(a => a.Score!.Value).ToList();
        Assert.Equal(scores.OrderBy(s => s), scores);
    }

    [Fact]
    public async Task Days_an_athlete_had_opted_out_are_never_counted_as_missed()
    {
        // Review: Lwazi withdraws HRV & wellness consent, then gives it again. Counting restarts at the new consent
        // (given today on the real clock, after the demo's "today"), so nothing is expected yet: never "low".
        var athlete = api.Client("Athlete", api.Id("Lwazi Zulu"));
        var centre = (await athlete.GetFromJsonAsync<ConsentCentreDto>("/api/me/consent"))!;
        Dictionary<string, bool> With(bool wellness) => centre.Choices.ToDictionary(c => c.Type, c => c.Type == "HrvWellness" ? wellness : c.Granted);
        await athlete.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(With(false), null));
        await athlete.PostAsJsonAsync("/api/me/consent", new ConsentChoicesDto(With(true), null));

        var trust = (await api.Client("Physio").GetFromJsonAsync<DataTrustDto>("/api/data-trust"))!;
        var lwazi = trust.Athletes.Single(a => a.Name == "Lwazi Zulu");
        Assert.Equal(("NothingExpected", 0, false), (lwazi.CheckIns.State, lwazi.CheckIns.Expected, lwazi.CheckIns.Low));
        Assert.Equal("Available", lwazi.Rpe.State);   // GPS & performance consent never changed: still counted
    }
}
