using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Redline.Analytics;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Planner;
using Redline.Api.Pulse;

namespace Redline.Api.Online;

/// <summary>
/// Makes the data for the online copy (docs/ONLINE.md): <c>dotnet Redline.Api.dll --record folder</c>. It starts the API,
/// signs in as every role and every player, asks everything the web app can ask, and writes down each answer with its
/// status, refusals included. So the online copy shows exactly what this API said, role by role.
/// </summary>
public static class OnlineRecorder
{
    public const string Flag = "--record";

    /// <summary>A recorded sign-in never runs out: there is no server left to refuse it.</summary>
    private const string Forever = "2099-01-01T00:00:00Z";

    private static readonly string[] Staff = ["HeadOfPerformance", "Coach", "Physio"];

    private static readonly string[] Everyone = ["/api/metrics", "/api/squad/overview", "/api/planner", "/api/rtp", "/api/data-trust", "/api/thresholds",
        "/api/onboarding/tracker", "/api/reports/weekly", "/api/pulse", "/api/me", "/api/me/card", "/api/me/consent", "/api/me/runs"];

    private static readonly string[] AboutAPlayer = ["summary", "lines", "load", "wellness", "hrv", "cmj", "medical", "growth"];

    /// <summary>The settings to record with: demo sign-in, and the public demo's rules (saving is refused).</summary>
    public static void Configure(IConfigurationManager configuration)
    {
        configuration[$"{DemoSettings.Section}:{nameof(DemoSettings.Enabled)}"] = "true";
        configuration[$"{DemoSettings.Section}:{nameof(DemoSettings.Public)}"] = "true";
    }

    public static async Task RunAsync(WebApplication app, string folder)
    {
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First().Replace("[::]", "localhost").Replace("0.0.0.0", "localhost")) };
        Directory.CreateDirectory(folder);

        var open = new JsonObject { ["/api/meta"] = await Ask(http, "/api/meta"), ["/api/auth/options"] = await Ask(http, "/api/auth/options") };
        // What every attempt to save something is told.
        using (var refused = await http.PostAsJsonAsync("/api/checkins/wellness", new { }))
        {
            open["refused"] = await Written(refused);
        }
        await Save(folder, "open", open);

        var data = await app.Services.GetRequiredService<SquadDataCache>().GetAsync(CancellationToken.None);
        if (!data.SeedRun.IsSynthetic || data.Athletes.Any(a => !a.IsSynthetic))
        {
            throw new InvalidOperationException("The online copy is public, so it can only be made from a generated season, never from real or imported players.");
        }
        var replays = await app.Services.GetRequiredService<ReplayLibrary>().ListAsync(CancellationToken.None);
        var players = data.Athletes.Select(a => a.Id).ToList();
        foreach (string role in Staff)
        {
            await SignIn(http, role, athleteId: null, out var answers);
            var paths = Everyone
                .Concat(players.SelectMany(id => AboutAPlayer.Select(part => $"/api/athletes/{id}/{part}").Append($"/api/onboarding/health-screen/{id}")))
                .Concat(Weeks(data).Select(week => $"/api/reports/weekly?week={week:yyyy-MM-dd}"));
            foreach (var replay in replays)
            {
                var dataset = await app.Services.GetRequiredService<ReplayLibrary>().GetAsync(replay.SessionId, CancellationToken.None);
                string path = $"/api/pulse/{replay.SessionId}";
                paths = paths.Append(path).Append($"{path}/summary")
                    .Concat(dataset!.Players.Where(p => p is not null).Select(p => $"{path}/heatmap/{p.Info.ObjectId}"));
            }
            await Record(http, answers, paths);
            answers["standardWeek"] = await StandardWeek(http);
            await Save(folder, role, answers);
        }
        foreach (int id in players)
        {
            await SignIn(http, "Athlete", id, out var answers);
            await Record(http, answers, Everyone.Concat(AboutAPlayer.Select(part => $"/api/athletes/{id}/{part}")));
            await Save(folder, $"Athlete-{id}", answers);
        }

        await SaveJson(folder, "planner", JsonSerializer.Serialize(PlannerEndpoints.InputFrom(data), JsonSerializerOptions.Web));
        await SaveJson(folder, "thresholds", JsonSerializer.Serialize(AnalyticsDefaults.All.ToDictionary(t => t.Key, t => data.Config.Get(t.Key))));
        foreach (var replay in replays)
        {
            var dataset = await app.Services.GetRequiredService<ReplayLibrary>().GetAsync(replay.SessionId, CancellationToken.None);
            await using var file = File.Create(Path.Combine(folder, $"replay-{replay.SessionId}.bin"));
            await using var gzip = new GZipStream(file, CompressionLevel.SmallestSize);
            ReplayFile.Write(gzip, dataset!);
        }
        await app.StopAsync();
        long bytes = new DirectoryInfo(folder).EnumerateFiles().Sum(f => f.Length);
        Console.WriteLine($"Recorded {Staff.Length} staff roles, {players.Count} players and {replays.Count} replay(s) to {folder}: {bytes / 1e6:0.0} MB.");
    }

    /// <summary>Signs in for real, then records the sign-in with the reader's name in place of the token.</summary>
    private static Task SignIn(HttpClient http, string role, int? athleteId, out JsonObject answers)
    {
        var recorded = new JsonObject();
        answers = recorded;
        return Run();

        async Task Run()
        {
            using var response = await http.PostAsJsonAsync("/api/auth/demo", new { role, athleteId });
            response.EnsureSuccessStatusCode();
            // The public demo limits requests per visitor, so each sign-in counts as a visitor of its own.
            http.DefaultRequestHeaders.Remove("X-Forwarded-For");
            http.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.0.0.{(athleteId ?? 0) + Array.IndexOf(Staff, role) + Staff.Length + 1}");
            var session = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string)session["accessToken"]!);
            session["accessToken"] = athleteId is null ? role : $"{role}-{athleteId}";
            session["expiresUtc"] = Forever;
            recorded["session"] = session;
        }
    }

    /// <summary>
    /// The planner's answer for the week it opens with, so it shows at once while the engine is still starting. The
    /// question is written exactly as the planner page asks it (web/src/features/planner/plan.ts): if the two ever
    /// differ, the engine simply works the answer out.
    /// </summary>
    private static async Task<JsonObject> StandardWeek(HttpClient http)
    {
        var setup = await http.GetFromJsonAsync<PlannerSetupDto>("/api/planner") ?? throw new InvalidOperationException("The planner didn't answer.");
        var templates = setup.Templates.ToDictionary(t => t.Key);
        var plan = new PlannerRequestDto(
            [.. setup.Days.Select(d => templates[d.DefaultTemplateKey]).Zip(setup.Days, (t, d) => new PlannedSessionDto(d.Date, t.Key, t.DurationMin, t.Rpe))],
            [.. setup.DefaultOverrides.OrderBy(o => o.AthleteId).ThenBy(o => o.Date)],
            []);
        string request = JsonSerializer.Serialize(plan, JsonSerializerOptions.Web);
        using var response = await http.PostAsync("/api/planner/project", new StringContent(request, System.Text.Encoding.UTF8, "application/json"));
        var answer = await Written(response);
        answer["request"] = JsonNode.Parse(request);
        return answer;
    }

    private static async Task Record(HttpClient http, JsonObject answers, IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            answers[path] = await Ask(http, path);
        }
    }

    private static async Task<JsonObject> Ask(HttpClient http, string path)
    {
        using var response = await http.GetAsync(path);
        return await Written(response);
    }

    private static async Task<JsonObject> Written(HttpResponseMessage response)
    {
        if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new InvalidOperationException($"{response.RequestMessage?.RequestUri} answered {(int)response.StatusCode}: nothing was recorded.");
        }
        string body = await response.Content.ReadAsStringAsync();
        return new JsonObject { ["status"] = (int)response.StatusCode, ["body"] = body.Length == 0 ? null : JsonNode.Parse(body) };
    }

    private static IEnumerable<DateOnly> Weeks(SquadData data)
    {
        static DateOnly Monday(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
        for (var week = Monday(data.SeedRun.FirstDate); week <= data.Today; week = week.AddDays(7))
        {
            yield return week;
        }
    }

    private static Task Save(string folder, string name, JsonObject answers) => SaveJson(folder, name, answers.ToJsonString());

    private static Task SaveJson(string folder, string name, string json) => File.WriteAllTextAsync(Path.Combine(folder, $"{name}.json"), json);
}
