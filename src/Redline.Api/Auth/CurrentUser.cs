using System.Globalization;
using System.Security.Claims;

namespace Redline.Api.Auth;

/// <summary>The four roles of brief §2. Every signed-in user has exactly one.</summary>
public enum UserRole
{
    /// <summary>Sees everything except clinical notes; default demo role.</summary>
    HeadOfPerformance,
    /// <summary>Readiness status, availability, load and planner. No medical notes, no raw wellness or HRV values.</summary>
    Coach,
    /// <summary>Everything, plus injury notes and RTP (POPIA s32: staff with a duty of confidentiality).</summary>
    Physio,
    /// <summary>Only their own data.</summary>
    Athlete,
}

/// <summary>
/// The signed-in caller, read from the claims of a validated JWT (see <see cref="TokenService"/>). Every permission is
/// decided here, on the server, so hiding something in the UI is never the only protection.
/// </summary>
/// <param name="Role">The user's role.</param>
/// <param name="AthleteId">The athlete's own id when <paramref name="Role"/> is Athlete.</param>
/// <param name="Actor">Who to write in the audit log: the account's email, or "demo-…" for a demo sign-in.</param>
public sealed record CurrentUser(UserRole Role, int? AthleteId, string Actor)
{
    public bool IsStaff => Role != UserRole.Athlete;

    /// <summary>Squad-wide views (Command Centre) are staff-only.</summary>
    public bool CanReadSquad => IsStaff;

    /// <summary>Staff can open any athlete; an athlete only themselves.</summary>
    public bool CanReadAthlete(int athleteId) => IsStaff || AthleteId == athleteId;

    /// <summary>
    /// Health detail (raw wellness answers, wellness item z-scores, HRV values, growth): POPIA s26 special personal
    /// information. Head of Performance, Physio, or the athlete themselves. A Coach sees the composite status only.
    /// </summary>
    public bool CanReadHealthDetail(int athleteId) =>
        Role is UserRole.HeadOfPerformance or UserRole.Physio || (Role == UserRole.Athlete && AthleteId == athleteId);

    /// <summary>Injury history and RTP status: Head of Performance, Physio, or the athlete themselves.</summary>
    public bool CanReadMedical(int athleteId) => CanReadHealthDetail(athleteId);

    /// <summary>
    /// Clinical notes (e.g. imaging findings): only staff bound by a duty of confidentiality, i.e. Physio/Medical (POPIA s32),
    /// or the athlete themselves. The Head of Performance sees the injury and RTP stage, not the clinical notes.
    /// </summary>
    public bool CanReadMedicalNotes(int athleteId) => Role == UserRole.Physio || (Role == UserRole.Athlete && AthleteId == athleteId);

    /// <summary>
    /// Reads the user from a validated token's claims. Returns null when the caller is not signed in or the claims don't
    /// describe a valid user (unknown role, athlete without an athlete id): such a caller gets a 401, never a guess.
    /// </summary>
    public static CurrentUser? FromPrincipal(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return null;
        }
        string? roleText = principal.FindFirst(AppClaims.Role)?.Value;
        // Enum.TryParse also accepts numbers ("0" = HeadOfPerformance): only role names are allowed.
        if (roleText is null || int.TryParse(roleText, out _) || !Enum.TryParse(roleText, out UserRole role) || !Enum.IsDefined(role))
        {
            return null;
        }
        int? athleteId = null;
        if (role == UserRole.Athlete)
        {
            string? idText = principal.FindFirst(AppClaims.AthleteId)?.Value;
            if (!int.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
            {
                return null;
            }
            athleteId = id;
        }
        string actor = principal.FindFirst(AppClaims.Actor)?.Value ?? $"user-{principal.FindFirst(AppClaims.Subject)?.Value}";
        return new CurrentUser(role, athleteId, actor);
    }
}

/// <summary>Rejects callers who are not signed in (401) and makes the <see cref="CurrentUser"/> available to endpoints.</summary>
public sealed class CurrentUserFilter : IEndpointFilter
{
    private const string ItemKey = "redline.current-user";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var user = CurrentUser.FromPrincipal(context.HttpContext.User);
        if (user is null)
        {
            return TypedResults.Problem("Sign in first.", statusCode: StatusCodes.Status401Unauthorized, title: "Not signed in");
        }
        context.HttpContext.Items[ItemKey] = user;
        return await next(context);
    }

    public static CurrentUser Current(HttpContext http) =>
        http.Items[ItemKey] as CurrentUser ?? throw new InvalidOperationException("CurrentUserFilter did not run.");
}
