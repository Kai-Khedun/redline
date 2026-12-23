namespace Redline.Api.Contracts;

/// <summary>Email and password sign-in.</summary>
public sealed record LoginRequestDto(string Email, string Password);

/// <summary>Demo sign-in (only when Demo:Enabled): pick a role, and for the Athlete role, which athlete.</summary>
public sealed record DemoLoginRequestDto(string Role, int? AthleteId);

/// <summary>An athlete setting up their own login at the end of onboarding, with their invite link's token.</summary>
public sealed record CreateAccountRequestDto(string Email, string Password);

/// <summary>A signed-in session: send <paramref name="AccessToken"/> as "Authorization: Bearer …" until <paramref name="ExpiresUtc"/>.</summary>
/// <param name="IsDemo">True for a demo sign-in (no account, no password).</param>
public sealed record AuthSessionDto(string AccessToken, DateTime ExpiresUtc, string Role, int? AthleteId, string DisplayName, bool IsDemo);

/// <summary>What the sign-in page can offer before anyone is signed in.</summary>
/// <param name="DemoSignIn">True when the server allows demo sign-in (fictional data only, never a real club).</param>
/// <param name="PublicDemo">True on the public demo, where nothing a visitor enters is saved.</param>
/// <param name="Roles">Demo roles to pick from (empty when demo sign-in is off).</param>
/// <param name="Athletes">Fictional athletes to sign in as (empty when demo sign-in is off).</param>
/// <param name="MinPasswordLength">The password rule, so the form can say it up front.</param>
public sealed record AuthOptionsDto(bool DemoSignIn, bool PublicDemo, IReadOnlyList<RoleDto> Roles, IReadOnlyList<AthleteOptionDto> Athletes, int MinPasswordLength);
