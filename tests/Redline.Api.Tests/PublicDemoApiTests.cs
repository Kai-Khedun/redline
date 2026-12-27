using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Redline.Api.Auth;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>Public demo mode: a stranger can look at everything, save nothing, and not use up the server.</summary>
[Trait("Category", "Integration")]
public sealed class PublicDemoApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string OneRun = """<gpx><trk><trkseg><trkpt lat="-29.85" lon="31.02"/></trkseg></trk></gpx>""";

    /// <summary>The settings docker-compose.public.yml uses: Production, a fixed key, public mode on.</summary>
    private WebApplicationFactory<ApiMarker> PublicApi() => api.WithSettings(
        ("environment", "Production"), ("Demo:Enabled", "true"), ("Demo:Public", "true"), ("Auth:SigningKey", "test-signing-key-that-is-at-least-32-characters"));

    private static async Task<HttpClient> SignIn(WebApplicationFactory<ApiMarker> factory, string role, int? athleteId = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/demo", new { role, athleteId });
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    [Fact]
    public async Task Every_endpoint_that_could_save_is_refused_except_the_few_that_save_nothing()
    {
        await using var factory = PublicApi();
        using var client = await SignIn(factory, "Physio");
        string[] allowed = ["POST /api/auth/demo", "POST /api/planner/project", "POST /api/runs/preview", "POST /api/live/", "DELETE /api/live/{code}", "POST /api/live/{code}/simulation"];
        var refused = new List<string>();

        // Every route the API has, not a list kept by hand: a new endpoint is checked the day it is added.
        foreach (var route in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            string pattern = "/" + route.RoutePattern.RawText!.TrimStart('/');
            foreach (string method in route.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
            {
                if (!pattern.StartsWith("/api/", StringComparison.Ordinal) || method == "GET" || allowed.Contains($"{method} {pattern}"))
                {
                    continue;
                }
                string path = System.Text.RegularExpressions.Regex.Replace(pattern, @"\{[^}]+\}", "1");
                var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) });
                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} answered {response.StatusCode}");
                Assert.Contains(PublicDemo.NothingSaved, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                refused.Add($"{method} {pattern}");
            }
        }

        Assert.Contains("POST /api/me/runs/", refused);
        Assert.Contains("POST /api/onboarding/{token}/health", refused);
        Assert.Contains("POST /api/onboarding/{token}/account", refused);
        Assert.True(refused.Count >= 20, $"Only {refused.Count} endpoints checked");
    }

    [Fact]
    public async Task A_player_s_check_in_run_and_consent_change_leave_no_trace()
    {
        int sipho = api.Id("Sipho Ndlovu");
        await using var factory = PublicApi();
        using var client = await SignIn(factory, "Athlete", sipho);
        await using var before = api.NewDb();
        int runs = await before.RecordedRuns.CountAsync(), wellness = await before.WellnessEntries.CountAsync(), consents = await before.ConsentRecords.CountAsync();

        await client.PostAsJsonAsync("/api/me/runs", new { fileName = "run.gpx", content = OneRun, name = "My street" });
        await client.PostAsJsonAsync("/api/checkins/wellness", new { sleep = 1, fatigue = 1, soreness = 1, stress = 1, mood = 1 });
        await client.PostAsJsonAsync("/api/me/consent", new { });

        await using var after = api.NewDb();
        Assert.Equal((runs, wellness, consents), (await after.RecordedRuns.CountAsync(), await after.WellnessEntries.CountAsync(), await after.ConsentRecords.CountAsync()));
    }

    [Fact]
    public async Task Looking_around_and_live_sessions_still_work()
    {
        await using var factory = PublicApi();
        var options = await factory.CreateClient().GetFromJsonAsync<AuthOptionsDto>("/api/auth/options");
        Assert.True(options!.PublicDemo);
        Assert.True(options.DemoSignIn);

        using var coach = await SignIn(factory, "Coach");
        Assert.Equal(HttpStatusCode.OK, (await coach.GetAsync("/api/squad/overview")).StatusCode);
        var live = await (await coach.PostAsync("/api/live", null)).Content.ReadFromJsonAsync<LiveSessionDto>();
        Assert.Equal(HttpStatusCode.NoContent, (await coach.DeleteAsync($"/api/live/{live!.Code}")).StatusCode);
        // Reached the file reader (400: one point is not a run), not the refusal (403).
        Assert.Equal(HttpStatusCode.BadRequest, (await coach.PostAsJsonAsync("/api/runs/preview", new { fileName = "run.gpx", content = OneRun })).StatusCode);
        // The coach still can't see what a coach can't see, and the API's own documentation is not published.
        Assert.Equal(HttpStatusCode.NotFound, (await coach.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Fact]
    public async Task One_visitor_is_slowed_down_and_another_is_not()
    {
        await using var factory = PublicApi();
        using var client = factory.CreateClient();
        async Task<HttpStatusCode> Upload(string visitor)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/runs/preview") { Content = JsonContent.Create(new { fileName = "run.gpx", content = OneRun }) };
            request.Headers.Add("X-Forwarded-For", visitor);
            return (await client.SendAsync(request)).StatusCode;
        }

        for (int i = 0; i < 12; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, await Upload("203.0.113.7"));
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, await Upload("203.0.113.7"));
        Assert.Equal(HttpStatusCode.BadRequest, await Upload("203.0.113.8"));
        // One home's IPv6 block is one visitor, whichever of its addresses it uses.
        for (int i = 1; i <= 12; i++)
        {
            await Upload($"2001:db8:1:1::{i}");
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, await Upload("2001:db8:1:1::99"));
        Assert.Equal(HttpStatusCode.BadRequest, await Upload("2001:db8:1:2::1"));
    }

    [Fact]
    public async Task Trying_codes_gets_a_phone_disconnected()
    {
        await using var phone = api.Hub("/hubs/live", null);
        var closed = new TaskCompletionSource();
        phone.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        await phone.StartAsync();
        for (int i = 0; i < 10; i++)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => phone.InvokeAsync<LiveRunnerDto>("Join", "WRONG1", "Guesser", false, "Adult"));
        }
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task Without_public_mode_nothing_is_refused()
    {
        var options = await api.Anonymous().GetFromJsonAsync<AuthOptionsDto>("/api/auth/options");
        Assert.False(options!.PublicDemo);
        // No consent in the body: the endpoint itself answers, not the public demo.
        var response = await api.Client("Athlete", api.Id("Sipho Ndlovu")).PostAsJsonAsync("/api/me/runs", new { fileName = "run.gpx", content = OneRun });
        Assert.DoesNotContain(PublicDemo.NothingSaved, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
