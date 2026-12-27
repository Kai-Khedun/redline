using System.Globalization;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Tests;

/// <summary>The layouts vest systems really use, taken from public files, each with a few rows.</summary>
public class VestFileReaderTests
{
    private static async Task<IReadOnlyList<VestRecording>> Read(string text) => await VestFileReader.ReadAsync(new StringReader(text));

    [Fact]
    public async Task An_OpenField_export_names_its_vest_and_player_above_the_table()
    {
        var one = Assert.Single(await Read(""""
            # OpenField Export : Tuesday,,,,
            # Reference time : 04/16/19 06:14:52 UTC,,,,
            # CentisecTime : 155539529240,,,,
            # DeviceId : 71,,,,
            # Speed Units : Kilometers Per Hour,,,,
            "# Period: ""Session""",,,,
            "# Athlete: ""Sipho Ndlovu""",,,,
            Timestamp,Seconds,Velocity,Acceleration,Odometer,Latitude,Longitude,Heart Rate,Player Load,Positional Quality (%),HDOP
            16/04/2019 06:14:52,0.0,0,0,0,0,0,0,0,0,0
            16/04/2019 06:14:52,0.1,1,0,0,-29.8285,31.0304,0,0,90,0.8
            16/04/2019 06:14:52,0.2,1,0,0,-29.8284,31.0305,0,0,90,0.8
            """"));
        Assert.Equal(("71", "Sipho Ndlovu"), (one.Device, one.PlayerName));
        Assert.Equal(new DateTime(2019, 4, 16, 6, 14, 52, 400, DateTimeKind.Utc), one.StartedUtc);
        Assert.Equal(2, one.Fixes.Count); // the row at 0, 0 was still looking for satellites
        Assert.Equal((0.1, -29.8284, 31.0305), (Math.Round(one.Fixes[1].TimeS, 6), one.Fixes[1].LatitudeDeg, one.Fixes[1].LongitudeDeg));
    }

    [Fact]
    public async Task Semicolons_and_decimal_commas_are_read_too()
    {
        var one = Assert.Single(await Read("""
            # DeviceId: 12
            # Athlete: "Thabo Khumalo"
            Timestamp;Velocity;Acceleration;Latitude;Longitude
            13/04/2026 15:00:00.1;12,5;0,1;-29,8285;31,0304
            13/04/2026 15:00:00.2;12,6;0,1;-29,8284;31,0305
            """));
        Assert.Equal(("12", "Thabo Khumalo"), (one.Device, one.PlayerName));
        Assert.Equal((0.1, -29.8284), (Math.Round(one.Fixes[1].TimeS, 6), one.Fixes[1].LatitudeDeg));
        Assert.Null(one.StartedUtc); // 05/08 could be May or August, so a written date is never trusted
    }

    [Fact]
    public async Task The_cloud_s_short_names_count_hundredths_of_a_second()
    {
        var one = Assert.Single(await Read("""
            ts,cs,lat,long,o,v,a,hr,pl,mp,sl,x,y
            1572409778,99,26.114677,31.222488,6741.51,0.03,-0.16,0,491.79,0.13,0.03,457.4,-587.7
            1572409779,9,26.114678,31.222488,6741.51,0.02,-0.15,0,491.8,0.09,0.03,457.4,-587.7
            """));
        Assert.Equal(0.1, one.Fixes[1].TimeS, 6);
        Assert.Equal(new DateOnly(2019, 10, 30), DateOnly.FromDateTime(one.StartedUtc!.Value));
        Assert.Null(one.Device);
    }

    [Fact]
    public async Task One_file_can_hold_the_whole_squad()
    {
        string rows = string.Join('\n', Enumerable.Range(0, 5).SelectMany(i => new[] { 3, 7 }.Select(vest =>
            string.Create(CultureInfo.InvariantCulture, $"DBFC-VEST-00{vest},Player {vest},{i / 10.0},{-29.8 + vest * 0.001 + i * 0.00001},31.03"))));
        var squad = await Read($"Device Id,Player Name,Seconds,Latitude,Longitude\n{rows}");
        Assert.Equal(["DBFC-VEST-003", "DBFC-VEST-007"], squad.Select(r => r.Device));
        Assert.All(squad, r => Assert.Equal(5, r.Fixes.Count));
        Assert.Equal(-29.793, squad[1].Fixes[0].LatitudeDeg, 6);
    }

    [Theory]
    [InlineData("Player,Total Distance,Sprints\nSipho,7900,12", "summary report")]
    [InlineData("Latitude,Longitude\n-29.8,31.0", "no time column")]
    [InlineData("", "couldn't find positions")]
    public async Task Other_files_are_refused_in_plain_words(string text, string expected)
    {
        var problem = await Assert.ThrowsAsync<RunFileException>(() => Read(text));
        Assert.Contains(expected, problem.Message, StringComparison.Ordinal);
    }
}
