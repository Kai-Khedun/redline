using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>Staff setup (brief §4.5): roster CSV import with inline validation, and the squad's thresholds.</summary>
public sealed class SetupApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Hop = "HeadOfPerformance";

    private async Task<(HttpStatusCode Status, RosterImportReportDto Report)> Import(string csv, bool dryRun, Dictionary<string, string>? mapping = null)
    {
        var response = await api.Client(Hop).PostAsJsonAsync("/api/roster/import", new RosterImportRequestDto(csv, mapping, dryRun));
        return (response.StatusCode, (await response.Content.ReadFromJsonAsync<RosterImportReportDto>())!);
    }

    [Fact]
    public async Task The_preview_maps_common_headers_and_shows_every_problem_on_its_row()
    {
        string mandlaDob;
        await using (var db = api.NewDb())
        {
            mandlaDob = (await db.Athletes.SingleAsync(a => a.FirstName == "Mandla")).DateOfBirth.ToString("yyyy-MM-dd");
        }
        string csv = "First Name;Surname;DOB;Pos;No;Foot;Height;Weight\r\n"
            + "Sizwe;Khumalo;14/03/2008;LB;31;L;176,5;68\r\n"         // fine (ZA date, comma decimals, semicolons)
            + $"Mandla;Mahlangu;{mandlaDob};CM;6;R;;\r\n"              // already in the squad: skipped, not an error
            + "Bheki;Shabalala;2008-02-30;CM;32;R;;\r\n"               // not a date
            + "Tumi;Radebe;2001-05-05;Libero;9;R;;\r\n"                // unknown position, and 9 is taken
            + "\"Van der Merwe, Jr\";Pieter;2000-01-01;ST;31;R;;\r\n"; // quoted comma is fine; 31 repeats row 2
        var (status, report) = await Import(csv, dryRun: true);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(("First Name", "DOB", "No"), (report.Mapping["FirstName"], report.Mapping["DateOfBirth"], report.Mapping["ShirtNumber"]));
        Assert.Equal(["Ready", "AlreadyInSquad", "Error", "Error", "Error"], report.Rows.Select(r => r.Status));
        Assert.Contains(report.Rows[2].Issues, i => i.Field == "DateOfBirth");
        Assert.Contains(report.Rows[3].Issues, i => i.Field == "Position");
        Assert.Contains(report.Rows[3].Issues, i => i.Field == "ShirtNumber" && i.Message.Contains("already"));
        Assert.Contains(report.Rows[4].Issues, i => i.Field == "ShirtNumber" && i.Message.Contains("row 2"));
        Assert.Equal("Van der Merwe, Jr", report.Rows[4].Values["FirstName"]);
        Assert.Equal((1, 3, 1), (report.Ready, report.WithErrors, report.AlreadyInSquad));

        // All or nothing: a file with errors is not imported.
        Assert.Equal(HttpStatusCode.BadRequest, (await Import(csv, dryRun: false)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").PostAsJsonAsync("/api/roster/import", new RosterImportRequestDto(csv, null, true))).StatusCode);
    }

    [Fact]
    public async Task A_clean_file_imports_and_importing_it_again_changes_nothing()
    {
        string csv = "first_name,last_name,date_of_birth,position,kit,height_cm,mass_kg\n"
            + "Ayabonga,Ndlela,2007-11-02,GK,40,188,79\n"
            + "Luyolo,Mabena,2006-06-21,RW,41,171.5,63\n";
        var (_, unmapped) = await Import(csv, dryRun: true);
        Assert.Contains(unmapped.FileErrors, e => e.Contains("shirt number"));   // "kit" isn't a known header

        var mapping = new Dictionary<string, string> { ["ShirtNumber"] = "kit" };
        var (status, imported) = await Import(csv, dryRun: false, mapping);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(imported.Imported);
        Assert.Equal(["Imported", "Imported"], imported.Rows.Select(r => r.Status));
        await using (var db = api.NewDb())
        {
            var luyolo = await db.Athletes.SingleAsync(a => a.FirstName == "Luyolo");
            Assert.Equal((41, "RW", Domain.Position.W), (luyolo.ShirtNumber, luyolo.PositionLabel, luyolo.Position));
            Assert.False(await db.ConsentRecords.AnyAsync(c => c.AthleteId == luyolo.Id)); // nothing is collected before onboarding
        }

        var (_, again) = await Import(csv, dryRun: false, mapping);
        Assert.Equal(["AlreadyInSquad", "AlreadyInSquad"], again.Rows.Select(r => r.Status));
        var options = (await api.Anonymous().GetFromJsonAsync<AuthOptionsDto>("/api/auth/options"))!;
        Assert.Equal(27, options.Athletes.Count);
    }

    [Fact]
    public async Task Thresholds_are_checked_as_a_set_and_only_the_head_of_performance_changes_them()
    {
        var view = (await api.Client("Coach").GetFromJsonAsync<ThresholdsDto>("/api/thresholds"))!;
        Assert.False(view.CanEdit);
        var all = view.Groups.SelectMany(g => g.Items).ToList();
        Assert.False(all.Single(t => t.Key == ConfigKeys.GpsIndividualSprintShareOfMss).Applied);
        Assert.True(all.Single(t => t.Key == ConfigKeys.LoadChronicWindowDays).IsWhole);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Athlete", api.Id("Sipho Ndlovu")).GetAsync("/api/thresholds")).StatusCode);

        var hsr = new ThresholdUpdateDto(new Dictionary<string, double> { [ConfigKeys.GpsHsrThresholdMs] = 5.56 });
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client("Coach").PutAsJsonAsync("/api/thresholds", hsr)).StatusCode);
        var saved = (await (await api.Client(Hop).PutAsJsonAsync("/api/thresholds", hsr)).Content.ReadFromJsonAsync<ThresholdsDto>())!;
        Assert.Equal(5.56, saved.Groups.SelectMany(g => g.Items).Single(t => t.Key == ConfigKeys.GpsHsrThresholdMs).Value);

        // Rejected: a chronic window longer than the history needed for it, a fraction of a day, an unknown key.
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).PutAsJsonAsync("/api/thresholds",
            new ThresholdUpdateDto(new Dictionary<string, double> { [ConfigKeys.LoadChronicWindowDays] = 42 }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).PutAsJsonAsync("/api/thresholds",
            new ThresholdUpdateDto(new Dictionary<string, double> { [ConfigKeys.CmjMaxAgeDays] = 7.5 }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(Hop).PutAsJsonAsync("/api/thresholds",
            new ThresholdUpdateDto(new Dictionary<string, double> { ["Gps.Vibes"] = 1 }))).StatusCode);

        // Back to the default removes the override.
        await api.Client(Hop).PutAsJsonAsync("/api/thresholds", new ThresholdUpdateDto(new Dictionary<string, double> { [ConfigKeys.GpsHsrThresholdMs] = AnalyticsDefaults.HsrThresholdMs }));
        await using var db = api.NewDb();
        Assert.False(await db.ThresholdConfigs.AnyAsync(t => t.Key == ConfigKeys.GpsHsrThresholdMs && t.Value != AnalyticsDefaults.HsrThresholdMs));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity.StartsWith("Threshold:")));
    }
}
