using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Redline.Api.Contracts;

namespace Redline.Api.Tests;

/// <summary>
/// Phase 6 sign-in (ASP.NET Core Identity + JWT): only a valid, signed, unexpired token from this server gets in, the
/// role inside it decides what the caller sees, the old demo header grants nothing, and demo sign-in can be switched off.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AuthApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // A known key for the tests that craft their own tokens (the default test host makes a random one).
    private const string Key = "test-signing-key-that-is-at-least-32-characters";
    private const string StaffPassword = "demo staff password for tests";

    private WebApplicationFactory<ApiMarker> KnownKeyApi() =>
        api.WithSettings(("Auth:SigningKey", Key), ("Demo:StaffPassword", StaffPassword));

    private static string Craft(Dictionary<string, object> claims, DateTime? expires = null, string audience = "redline-web", string key = Key)
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "redline-api",
            Audience = audience,
            IssuedAt = (expires ?? now.AddHours(1)).AddHours(-2),
            NotBefore = (expires ?? now.AddHours(1)).AddHours(-2),
            Expires = expires ?? now.AddHours(1),
            Claims = claims,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        });
    }

    private static Dictionary<string, object> Claims(string role, int? athleteId = null)
    {
        var claims = new Dictionary<string, object> { ["sub"] = "test", ["name"] = "Test", ["role"] = role, ["actor"] = "test" };
        if (athleteId is not null)
        {
            claims["athlete_id"] = athleteId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return claims;
    }

    private static async Task<HttpStatusCode> StatusWith(WebApplicationFactory<ApiMarker> factory, string? token, string path)
    {
        using var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return (await client.GetAsync(path)).StatusCode;
    }

    [Fact]
    public async Task Without_a_token_only_the_public_endpoints_answer()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/squad/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/rtp")).StatusCode);

        // The public meta (header, badge, credits) carries no athlete names.
        string meta = await api.Anonymous().GetStringAsync("/api/meta");
        Assert.Contains("Durban Breakers", meta);
        Assert.DoesNotContain("Sipho", meta);
    }

    [Fact]
    public async Task The_old_demo_headers_grant_nothing()
    {
        using var client = api.Anonymous();
        client.DefaultRequestHeaders.Add("X-Demo-Role", "HeadOfPerformance");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/squad/overview")).StatusCode);
    }

    [Fact]
    public async Task Only_tokens_signed_by_this_server_with_a_valid_role_are_accepted()
    {
        await using var app = KnownKeyApi();
        int sipho = api.Id("Sipho Ndlovu");

        Assert.Equal(HttpStatusCode.OK, await StatusWith(app, Craft(Claims("HeadOfPerformance")), "/api/squad/overview"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, Craft(Claims("HeadOfPerformance"), key: "another-key-that-is-at-least-32-characters-long"), "/api/squad/overview"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, Craft(Claims("HeadOfPerformance"), expires: DateTime.UtcNow.AddMinutes(-5)), "/api/squad/overview"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, Craft(Claims("HeadOfPerformance"), audience: "someone-else"), "/api/squad/overview"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, Craft(Claims("Owner")), "/api/squad/overview"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, Craft(Claims("0")), "/api/squad/overview"));   // numbers are not role names
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, Craft(Claims("Athlete")), "/api/me"));         // athlete id missing
        Assert.Equal(HttpStatusCode.OK, await StatusWith(app, Craft(Claims("Athlete", sipho)), "/api/me"));

        // "alg": "none": an unsigned token with a valid-looking body.
        string unsigned = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "redline-api", Audience = "redline-web", Expires = DateTime.UtcNow.AddHours(1), Claims = Claims("HeadOfPerformance"),
        });
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWith(app, unsigned, "/api/squad/overview"));
    }

    [Fact]
    public async Task Staff_sign_in_with_email_and_password_and_the_role_comes_from_the_account()
    {
        await using var app = KnownKeyApi();
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("coach@durbanbreakers.example", StaffPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = (await response.Content.ReadFromJsonAsync<AuthSessionDto>())!;
        Assert.Equal("Coach", session.Role);
        Assert.False(session.IsDemo);

        // The Coach's token sees the squad but not Liam's medical record (brief §2), enforced in the API.
        Assert.Equal(HttpStatusCode.OK, await StatusWith(app, session.AccessToken, "/api/squad/overview"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusWith(app, session.AccessToken, $"/api/athletes/{api.Id("Liam Petersen")}/medical"));

        // A wrong password and an unknown email get the same answer.
        var wrong = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("coach@durbanbreakers.example", "not the password"));
        var nobody = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("nobody@durbanbreakers.example", StaffPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, nobody.StatusCode);
        Assert.Equal((await wrong.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Detail,
            (await nobody.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Detail);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        await using var app = KnownKeyApi();
        using var client = app.CreateClient();
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("physio@durbanbreakers.example", $"wrong guess {attempt}"));
        }
        // Even the right password is refused while the account is locked.
        var locked = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("physio@durbanbreakers.example", StaffPassword));
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
    }

    [Fact]
    public async Task Demo_sign_in_can_be_switched_off()
    {
        await using var app = api.WithSettings(("Demo:Enabled", "false"));
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/auth/demo", new { role = "HeadOfPerformance" })).StatusCode);
        var options = (await client.GetFromJsonAsync<AuthOptionsDto>("/api/auth/options"))!;
        Assert.False(options.DemoSignIn);
        Assert.Empty(options.Athletes); // no squad list for anyone who isn't signed in
    }

    [Fact]
    public async Task Demo_sign_in_checks_the_role_and_the_athlete()
    {
        using var client = api.Anonymous();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/demo", new { role = "Athlete" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/demo", new { role = "Athlete", athleteId = 99999 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/demo", new { role = "Owner" })).StatusCode);
        var session = (await (await client.PostAsJsonAsync("/api/auth/demo", new { role = "Physio" })).Content.ReadFromJsonAsync<AuthSessionDto>())!;
        Assert.True(session.IsDemo);
        Assert.Equal("Physio / Medical (demo)", session.DisplayName);
    }
}
