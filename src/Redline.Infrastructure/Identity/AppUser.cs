using Microsoft.AspNetCore.Identity;
using Redline.Domain;

namespace Redline.Infrastructure.Identity;

/// <summary>
/// A sign-in account (ASP.NET Core Identity): a staff member, or an athlete who set up a login at the end of onboarding.
/// The password is stored only as an Identity hash (PBKDF2). Each account has exactly one role (AspNetUserRoles).
/// </summary>
public class AppUser : IdentityUser<int>
{
    /// <summary>Name shown in the app header, e.g. "Kayden Moodley".</summary>
    public required string DisplayName { get; set; }

    /// <summary>Set for athlete accounts: the athlete this login belongs to (one account per athlete).</summary>
    public int? AthleteId { get; set; }
    public Athlete? Athlete { get; set; }
}

/// <summary>Role names stored in AspNetRoles. They match the API's UserRole enum names.</summary>
public static class AppRoles
{
    public const string HeadOfPerformance = "HeadOfPerformance";
    public const string Coach = "Coach";
    public const string Physio = "Physio";
    public const string Athlete = "Athlete";

    /// <summary>The four roles, seeded by migration with fixed ids so every database has the same rows.</summary>
    public static readonly IReadOnlyList<IdentityRole<int>> Seed =
    [
        new() { Id = 1, Name = HeadOfPerformance, NormalizedName = "HEADOFPERFORMANCE", ConcurrencyStamp = "role-1" },
        new() { Id = 2, Name = Coach, NormalizedName = "COACH", ConcurrencyStamp = "role-2" },
        new() { Id = 3, Name = Physio, NormalizedName = "PHYSIO", ConcurrencyStamp = "role-3" },
        new() { Id = 4, Name = Athlete, NormalizedName = "ATHLETE", ConcurrencyStamp = "role-4" },
    ];
}
