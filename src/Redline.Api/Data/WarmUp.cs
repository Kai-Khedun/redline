using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Redline.Api.Auth;
using Redline.Api.Pulse;
using Redline.Api.Views;
using Redline.Domain;

namespace Redline.Api.Data;

/// <summary>Prepares the squad and every replay in the background when the API starts, so the first visitor doesn't wait.</summary>
public sealed class WarmUp(SquadDataCache squad, ReplayLibrary library, IOptions<JsonOptions> json, ILogger<WarmUp> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await squad.WarmUpAsync(stoppingToken);
            // Everyone opens Today first, and .NET is slowest the first time it runs a piece of code. So write that page once
            // and throw it away.
            var data = await squad.GetAsync(stoppingToken);
            JsonSerializer.Serialize(SquadOverview.Build(data, new CurrentUser(UserRole.HeadOfPerformance, null, "warm-up")), json.Value.SerializerOptions);

            foreach (var row in await library.ListAsync(stoppingToken))
            {
                await library.GetAsync(row.SessionId, stoppingToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Warm-up failed; the squad and the replays will load on first use.");
        }
    }
}
