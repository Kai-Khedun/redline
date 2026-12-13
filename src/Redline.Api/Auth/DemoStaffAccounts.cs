using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Redline.Infrastructure.Identity;

namespace Redline.Api.Auth;

/// <summary>
/// When Demo:StaffPassword is set, makes sure the three demo staff accounts exist so email + password sign-in can be
/// shown on a local stack. Without that setting it does nothing (a real club creates its own accounts).
/// </summary>
public sealed class DemoStaffAccounts(IServiceScopeFactory scopes, IOptions<DemoSettings> demo, ILogger<DemoStaffAccounts> log) : IHostedService
{
    /// <summary>The demo staff: email, display name, role. The domain is reserved for examples (RFC 2606).</summary>
    public static readonly IReadOnlyList<(string Email, string Name, string Role)> Accounts =
    [
        ("performance@durbanbreakers.example", "Head of Performance (demo)", AppRoles.HeadOfPerformance),
        ("coach@durbanbreakers.example", "Coach (demo)", AppRoles.Coach),
        ("physio@durbanbreakers.example", "Physio (demo)", AppRoles.Physio),
    ];

    /// <summary>Runs before the API starts listening, so the accounts exist before the first sign-in.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        string? password = demo.Value.StaffPassword;
        if (string.IsNullOrEmpty(password))
        {
            return;
        }
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            foreach (var (email, name, role) in Accounts)
            {
                if (await users.FindByEmailAsync(email) is not null)
                {
                    continue; // already there: keep its password as it is
                }
                var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = name };
                var created = await users.CreateAsync(user, password);
                if (!created.Succeeded)
                {
                    log.LogWarning("Demo account {Email} not created: {Errors}", email, string.Join(" ", created.Errors.Select(e => e.Description)));
                    continue;
                }
                await users.AddToRoleAsync(user, role);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Demo staff accounts not set up; demo sign-in still works.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
