namespace Redline.Api.Auth;

/// <summary>Claim names in Redline's tokens. Short JWT names, read as-is (inbound claim mapping is off).</summary>
public static class AppClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Role = "role";
    public const string AthleteId = "athlete_id";
    /// <summary>Who the audit log names: the account's email, or "demo-…" for a demo sign-in.</summary>
    public const string Actor = "actor";
    /// <summary>How the user signed in: "pwd" (password) or "demo" (RFC 8176 amr values; "demo" is ours).</summary>
    public const string Method = "amr";
}

/// <summary>Token settings, from configuration section "Auth" (env Auth__SigningKey, …).</summary>
public sealed class AuthSettings
{
    public const string Section = "Auth";

    public string Issuer { get; set; } = "redline-api";
    public string Audience { get; set; } = "redline-web";

    /// <summary>
    /// HMAC-SHA256 signing key, at least <see cref="MinSigningKeyLength"/> characters. Required outside Development;
    /// in Development a random key is made at start-up (every restart then signs everyone out).
    /// </summary>
    public string? SigningKey { get; set; }

    /// <summary>How long a sign-in lasts: one working day, then sign in again (there are no refresh tokens).</summary>
    public int TokenLifetimeHours { get; set; } = 8;

    /// <summary>HS256 needs a key at least as long as its 256-bit output (RFC 7518 §3.2): 32 bytes.</summary>
    public const int MinSigningKeyLength = 32;

    /// <summary>
    /// Minimum password length, with no composition rules (upper/digit/symbol): OWASP ASVS 4.0.3 V2.1.1 (at least 12)
    /// and NIST SP 800-63B §5.1.1.2 (length matters, composition rules don't help).
    /// </summary>
    public const int MinPasswordLength = 12;

    /// <summary>Wrong passwords in a row before the account is locked (ASP.NET Core Identity's default).</summary>
    public const int MaxFailedAttempts = 5;

    /// <summary>How long a locked account stays locked.</summary>
    public const int LockoutMinutes = 15;
}

/// <summary>Demo settings, from configuration section "Demo". Both are off unless configured.</summary>
public sealed class DemoSettings
{
    public const string Section = "Demo";

    /// <summary>
    /// Allows "sign in as a role" without a password (the presenter's role switcher, brief §2). Only for fictional data:
    /// anyone who can reach the API can then act as any role. On the internet, turn on <see cref="Public"/> too.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>Public demo mode: visitors can look at everything and save nothing (see <see cref="PublicDemo"/>).</summary>
    public bool Public { get; set; }

    /// <summary>When set, the three demo staff accounts are created with this password so email sign-in can be shown too.</summary>
    public string? StaffPassword { get; set; }
}
