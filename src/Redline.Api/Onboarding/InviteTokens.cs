using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Onboarding;

/// <summary>
/// Magic-link tokens: 32 random bytes, base64url. Only the SHA-256 of a token is stored, so the link is shown once.
/// A new link for the same athlete (and kind) revokes the previous one.
/// </summary>
public static class InviteTokens
{
    /// <summary>Links expire after two weeks.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    /// <summary>A new random token.</summary>
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Lower-case hex SHA-256 of a token.</summary>
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Creates a link (revoking older live ones of the same kind for the athlete) and returns the raw token.</summary>
    public static async Task<(string Token, OnboardingInvite Invite)> IssueAsync(RedlineDbContext db, int athleteId, InviteKind kind, int? guardianId, DateTime nowUtc, CancellationToken ct)
    {
        var live = await db.OnboardingInvites.Where(i => i.AthleteId == athleteId && i.Kind == kind && i.RevokedUtc == null).ToListAsync(ct);
        foreach (var old in live)
        {
            old.RevokedUtc = nowUtc;
        }
        string token = NewToken();
        var invite = new OnboardingInvite
        {
            AthleteId = athleteId,
            GuardianId = guardianId,
            Kind = kind,
            TokenHash = Hash(token),
            CreatedUtc = nowUtc,
            ExpiresUtc = nowUtc + Lifetime,
        };
        db.OnboardingInvites.Add(invite);
        return (token, invite);
    }

    /// <summary>The live invite for a token, or null (unknown, revoked, expired or the wrong kind).</summary>
    public static Task<OnboardingInvite?> FindAsync(RedlineDbContext db, string token, InviteKind kind, DateTime nowUtc, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64)
        {
            return Task.FromResult<OnboardingInvite?>(null);
        }
        string hash = Hash(token);
        return db.OnboardingInvites.Include(i => i.Athlete).Include(i => i.Guardian)
            .FirstOrDefaultAsync(i => i.TokenHash == hash && i.Kind == kind && i.RevokedUtc == null && i.ExpiresUtc > nowUtc, ct);
    }
}
