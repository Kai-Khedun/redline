using System.Globalization;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Redline.Api.Contracts;

namespace Redline.Api.Auth;

/// <summary>Issues the signed JWTs the API accepts (HS256, issuer + audience + expiry checked on every request).</summary>
public sealed class TokenService(SymmetricSecurityKey key, AuthSettings settings, TimeProvider clock)
{
    /// <summary>Signs a token for one user and returns it with what the web app needs to show who is signed in.</summary>
    /// <param name="subject">Account id, or a "demo-…" name for a demo sign-in.</param>
    /// <param name="actor">The name the audit log will use.</param>
    public AuthSessionDto Issue(UserRole role, int? athleteId, string subject, string displayName, string actor, bool isDemo)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime expires = now.AddHours(settings.TokenLifetimeHours);

        var claims = new Dictionary<string, object>
        {
            [AppClaims.Subject] = subject,
            [AppClaims.Name] = displayName,
            [AppClaims.Role] = role.ToString(),
            [AppClaims.Actor] = actor,
            [AppClaims.Method] = isDemo ? "demo" : "pwd",
        };
        if (athleteId is not null)
        {
            claims[AppClaims.AthleteId] = athleteId.Value.ToString(CultureInfo.InvariantCulture);
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Claims = claims,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };
        string token = new JsonWebTokenHandler().CreateToken(descriptor);
        return new AuthSessionDto(token, expires, role.ToString(), athleteId, displayName, isDemo);
    }

    /// <summary>The checks every incoming token must pass. Shared by the API and the SignalR hub.</summary>
    public static TokenValidationParameters ValidationParameters(SymmetricSecurityKey key, AuthSettings settings) => new()
    {
        ValidIssuer = settings.Issuer,
        ValidAudience = settings.Audience,
        IssuerSigningKey = key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // refuses "alg: none" and algorithm swaps
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = TimeSpan.FromMinutes(1),
        NameClaimType = AppClaims.Name,
        RoleClaimType = AppClaims.Role,
    };

    /// <summary>The signing key from configuration; in Development a random one if none is set.</summary>
    public static SymmetricSecurityKey LoadKey(AuthSettings settings, bool isDevelopment)
    {
        if (!string.IsNullOrEmpty(settings.SigningKey))
        {
            if (settings.SigningKey.Length < AuthSettings.MinSigningKeyLength)
            {
                throw new InvalidOperationException($"Auth:SigningKey must be at least {AuthSettings.MinSigningKeyLength} characters.");
            }
            return new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(settings.SigningKey));
        }
        if (!isDevelopment)
        {
            throw new InvalidOperationException("Auth:SigningKey is required outside Development (env Auth__SigningKey).");
        }
        return new SymmetricSecurityKey(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
    }

}
