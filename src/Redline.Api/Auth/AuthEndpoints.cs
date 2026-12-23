using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Onboarding;
using Redline.Domain;
using Redline.Infrastructure;
using Redline.Infrastructure.Identity;

namespace Redline.Api.Auth;

/// <summary>
/// Sign-in (brief §12 Phase 6: ASP.NET Core Identity + JWT). Staff and athletes sign in with email and password and get
/// a signed token that every other endpoint checks. On a local demo stack the presenter can also sign in as a role with
/// one click (Demo:Enabled), which keeps the brief's "flip to Coach and watch health data disappear" moment.
/// </summary>
public static class AuthEndpoints
{
    public static void MapAuthApi(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Sign-in");
        auth.MapGet("/options", GetOptions);
        auth.MapPost("/login", Login);
        auth.MapPost("/demo", DemoLogin);

        // An athlete sets up their login with the invite link they onboarded with.
        app.MapPost("/api/onboarding/{token}/account", CreateAccount).WithTags("Onboarding (athlete link)");
    }

    /// <summary>The demo roles, shown on the sign-in page and in the role switcher.</summary>
    public static readonly IReadOnlyList<RoleDto> Roles =
    [
        new(nameof(UserRole.HeadOfPerformance), "Head of Performance", "All squad data except clinical notes and health-screen answers"),
        new(nameof(UserRole.Coach), "Coach", "Readiness status, availability, load and planner. No readiness index, medical notes or raw wellness."),
        new(nameof(UserRole.Physio), "Physio / Medical", "All squad data, including clinical injury notes"),
        new(nameof(UserRole.Athlete), "Athlete", "Only their own data"),
    ];

    private static async Task<Ok<AuthOptionsDto>> GetOptions(IOptions<DemoSettings> demo, SquadDataCache cache, CancellationToken ct)
    {
        if (!demo.Value.Enabled)
        {
            return TypedResults.Ok(new AuthOptionsDto(false, demo.Value.Public, [], [], AuthSettings.MinPasswordLength));
        }
        var data = await cache.GetAsync(ct);
        return TypedResults.Ok(new AuthOptionsDto(true, demo.Value.Public, Roles,
            [.. data.Athletes.Select(a => new AthleteOptionDto(a.Id, a.FullName, a.ShirtNumber))], AuthSettings.MinPasswordLength));
    }

    /// <summary>
    /// Email + password. A wrong email and a wrong password get the same answer, so the form can't be used to find out
    /// who has an account. Five wrong passwords in a row lock the account for 15 minutes (Identity lockout).
    /// </summary>
    private static async Task<Results<Ok<AuthSessionDto>, ProblemHttpResult>> Login(LoginRequestDto request, UserManager<AppUser> users,
        SignInManager<AppUser> signIn, TokenService tokens)
    {
        var wrong = TypedResults.Problem("The email or password is wrong.", statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed");
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return wrong;
        }
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return wrong;
        }
        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return TypedResults.Problem($"Too many wrong passwords. Try again in {AuthSettings.LockoutMinutes} minutes.",
                statusCode: StatusCodes.Status429TooManyRequests, title: "Account locked for now");
        }
        if (!result.Succeeded)
        {
            return wrong;
        }
        var roles = await users.GetRolesAsync(user);
        if (roles.Count != 1 || !Enum.TryParse(roles[0], out UserRole role) || (role == UserRole.Athlete) != (user.AthleteId is not null))
        {
            return TypedResults.Problem("This account has no usable role. Ask the Head of Performance.", statusCode: StatusCodes.Status403Forbidden, title: "Account not set up");
        }
        return TypedResults.Ok(tokens.Issue(role, user.AthleteId, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            user.DisplayName, user.Email!, isDemo: false));
    }

    /// <summary>One-click sign-in as a role (demo only). Off unless Demo:Enabled is true: then it is a 404.</summary>
    private static async Task<Results<Ok<AuthSessionDto>, ProblemHttpResult, NotFound>> DemoLogin(DemoLoginRequestDto request,
        IOptions<DemoSettings> demo, SquadDataCache cache, TokenService tokens, CancellationToken ct)
    {
        if (!demo.Value.Enabled)
        {
            return TypedResults.NotFound();
        }
        // Only role names: Enum.TryParse would also accept "0" (= HeadOfPerformance).
        if (Roles.SingleOrDefault(r => r.Key == request.Role) is not { } picked)
        {
            return TypedResults.Problem("Pick HeadOfPerformance, Coach, Physio or Athlete.", statusCode: StatusCodes.Status400BadRequest, title: "Unknown role");
        }
        var role = Enum.Parse<UserRole>(picked.Key);
        if (role != UserRole.Athlete)
        {
            string name = $"demo-{role}";
            return TypedResults.Ok(tokens.Issue(role, null, name, $"{picked.Label} (demo)", name, isDemo: true));
        }
        var data = await cache.GetAsync(ct);
        if (request.AthleteId is not { } athleteId || data.Find(athleteId) is not { } athlete)
        {
            return TypedResults.Problem("Pick one of the squad's athletes.", statusCode: StatusCodes.Status400BadRequest, title: "Unknown athlete");
        }
        string subject = $"demo-athlete-{athlete.Id}";
        return TypedResults.Ok(tokens.Issue(UserRole.Athlete, athlete.Id, subject, athlete.FullName, subject, isDemo: true));
    }

    /// <summary>
    /// The athlete chooses an email and password at the end of onboarding (once their card is minted), using their
    /// invite link. One account per athlete. Returns a signed-in session so the app opens straight away.
    /// </summary>
    private static async Task<Results<Ok<AuthSessionDto>, ProblemHttpResult>> CreateAccount(string token, CreateAccountRequestDto request,
        RedlineDbContext db, UserManager<AppUser> users, TokenService tokens, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (await InviteTokens.FindAsync(db, token, InviteKind.Athlete, now, ct) is not { } invite)
        {
            return TypedResults.Problem("This link has expired or been replaced. Ask staff for a new one.", statusCode: StatusCodes.Status404NotFound, title: "Link not valid");
        }
        bool minted = await db.OnboardingProgress.AnyAsync(o => o.AthleteId == invite.AthleteId && o.Step == OnboardingStep.CardMint && o.State == OnboardingState.Complete, ct);
        if (!minted)
        {
            return TypedResults.Problem("Finish onboarding first: your login is the last step.", statusCode: StatusCodes.Status409Conflict, title: "Not yet");
        }
        if (await db.Users.AnyAsync(u => u.AthleteId == invite.AthleteId, ct))
        {
            return TypedResults.Problem("You already have a login. Sign in with it instead.", statusCode: StatusCodes.Status409Conflict, title: "Login exists");
        }
        string email = (request.Email ?? "").Trim();
        // The audit log keeps the email as the actor, and its column holds 96 characters.
        if (email.Length > 96 || !new EmailAddressAttribute().IsValid(email))
        {
            return TypedResults.Problem("Enter a valid email address (up to 96 characters).", statusCode: StatusCodes.Status400BadRequest, title: "Please check your email");
        }

        var user = new AppUser { UserName = email, Email = email, DisplayName = invite.Athlete.FullName, AthleteId = invite.AthleteId };
        var created = await users.CreateAsync(user, request.Password ?? "");
        if (!created.Succeeded)
        {
            // Identity's own messages ("Passwords must be at least 12 characters.", "Email … is already taken.").
            return TypedResults.Problem(string.Join(" ", created.Errors.Select(e => e.Description)), statusCode: StatusCodes.Status400BadRequest, title: "Please check your login");
        }
        var added = await users.AddToRoleAsync(user, AppRoles.Athlete);
        if (!added.Succeeded)
        {
            await users.DeleteAsync(user);
            return TypedResults.Problem("The login could not be set up. Try again.", statusCode: StatusCodes.Status500InternalServerError, title: "Something went wrong");
        }
        return TypedResults.Ok(tokens.Issue(UserRole.Athlete, invite.AthleteId, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            user.DisplayName, email, isDemo: false));
    }
}
