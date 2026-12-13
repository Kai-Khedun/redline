namespace Redline.Api.Demo;

/// <summary>Demo roles (brief §2). Real authentication (Identity + JWT) replaces the header in Phase 6.</summary>
public enum DemoRole
{
    /// <summary>Sees everything; default demo role.</summary>
    HeadOfPerformance,
    /// <summary>Readiness status, availability, load and planner. No medical notes, no raw wellness or HRV values.</summary>
    Coach,
    /// <summary>Everything, plus injury notes and RTP (POPIA s32: staff with a duty of confidentiality).</summary>
    Physio,
    /// <summary>Only their own data.</summary>
    Athlete,
}

/// <summary>
/// The caller, from the <c>X-Demo-Role</c> (and, for athletes, <c>X-Demo-Athlete-Id</c>) header. Every permission is
/// decided here, on the server, so hiding something in the UI is never the only protection.
/// </summary>
/// <param name="Role">Demo role.</param>
/// <param name="AthleteId">The athlete's own id when <paramref name="Role"/> is Athlete.</param>
public sealed record DemoUser(DemoRole Role, int? AthleteId)
{
    public const string RoleHeader = "X-Demo-Role";
    public const string AthleteHeader = "X-Demo-Athlete-Id";

    /// <summary>Name written to the audit log.</summary>
    public string Actor => Role == DemoRole.Athlete ? $"demo-athlete-{AthleteId}" : $"demo-{Role}";

    public bool IsStaff => Role != DemoRole.Athlete;

    /// <summary>Squad-wide views (Command Centre) are staff-only.</summary>
    public bool CanReadSquad => IsStaff;

    /// <summary>Staff can open any athlete; an athlete only themselves.</summary>
    public bool CanReadAthlete(int athleteId) => IsStaff || AthleteId == athleteId;

    /// <summary>
    /// Health detail (raw wellness answers, wellness item z-scores, HRV values, growth): POPIA s26 special personal
    /// information. Head of Performance, Physio, or the athlete themselves. A Coach sees the composite status only.
    /// </summary>
    public bool CanReadHealthDetail(int athleteId) =>
        Role is DemoRole.HeadOfPerformance or DemoRole.Physio || (Role == DemoRole.Athlete && AthleteId == athleteId);

    /// <summary>Injury history and RTP status: Head of Performance, Physio, or the athlete themselves.</summary>
    public bool CanReadMedical(int athleteId) => CanReadHealthDetail(athleteId);

    /// <summary>
    /// Clinical notes (e.g. imaging findings): only staff bound by a duty of confidentiality, i.e. Physio/Medical (POPIA s32),
    /// or the athlete themselves. The Head of Performance sees the injury and RTP stage, not the clinical notes.
    /// </summary>
    public bool CanReadMedicalNotes(int athleteId) => Role == DemoRole.Physio || (Role == DemoRole.Athlete && AthleteId == athleteId);

    /// <summary>Reads the demo role from the X-Demo-Role / X-Demo-Athlete-Id headers.</summary>
    public static bool TryParse(HttpRequest request, out DemoUser? user, out string? error) =>
        TryParse(request.Headers[RoleHeader].FirstOrDefault(), request.Headers[AthleteHeader].FirstOrDefault(), RoleHeader, AthleteHeader, out user, out error);

    /// <summary>
    /// Reads the demo role from the query string (<c>?role=Coach</c>, plus <c>&amp;athleteId=13</c> for an athlete). Used by
    /// the Pulse hub, because browsers can't send custom headers on a WebSocket. Phase 6 replaces both with a JWT.
    /// </summary>
    public static bool TryParseQuery(HttpRequest request, out DemoUser? user, out string? error) =>
        TryParse(request.Query["role"].FirstOrDefault(), request.Query["athleteId"].FirstOrDefault(), "role", "athleteId", out user, out error);

    private static bool TryParse(string? roleText, string? athleteText, string roleName, string athleteName, out DemoUser? user, out string? error)
    {
        user = null;
        error = null;
        if (string.IsNullOrWhiteSpace(roleText))
        {
            error = $"The {roleName} value is required (HeadOfPerformance, Coach, Physio or Athlete).";
            return false;
        }
        // Enum.TryParse also accepts numbers ("0" = HeadOfPerformance): only role names are allowed.
        if (int.TryParse(roleText, out _) || !Enum.TryParse(roleText, ignoreCase: true, out DemoRole role) || !Enum.IsDefined(role))
        {
            error = $"Unknown role '{roleText}'.";
            return false;
        }
        int? athleteId = null;
        if (role == DemoRole.Athlete)
        {
            if (!int.TryParse(athleteText, out int id) || id <= 0)
            {
                error = $"The Athlete role needs the {athleteName} value.";
                return false;
            }
            athleteId = id;
        }
        user = new DemoUser(role, athleteId);
        return true;
    }
}

/// <summary>Rejects requests without valid demo headers and makes the <see cref="DemoUser"/> available to endpoints.</summary>
public sealed class DemoUserFilter : IEndpointFilter
{
    private const string ItemKey = "redline.demo-user";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!DemoUser.TryParse(context.HttpContext.Request, out var user, out string? error))
        {
            return TypedResults.Problem(error, statusCode: StatusCodes.Status400BadRequest, title: "Missing or invalid demo role");
        }
        context.HttpContext.Items[ItemKey] = user;
        return await next(context);
    }

    public static DemoUser Current(HttpContext http) =>
        http.Items[ItemKey] as DemoUser ?? throw new InvalidOperationException("DemoUserFilter did not run.");
}
