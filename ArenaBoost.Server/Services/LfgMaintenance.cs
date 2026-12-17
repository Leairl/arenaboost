namespace ArenaBoost.Server.Services;

// runs in the background every minute: ends groups nobody finished accepting, matches the queue again (people who
// came back, renewed their membership or were freed by a group falling apart), and keeps the ratings on active
// postings fresh from Blizzard, a few characters per run so the API is never hammered
public class LfgMaintenance(IServiceScopeFactory scopes, ILogger<LfgMaintenance> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);
    private const int RefreshPerRun = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var queue = scope.ServiceProvider.GetRequiredService<LfgQueueService>();
                await queue.ExpireProposals();
                await queue.MatchAll();

                var battleNet = scope.ServiceProvider.GetRequiredService<BattleNetService>();
                if (!battleNet.Enabled) continue;
                var postings = scope.ServiceProvider.GetRequiredService<LfgPostingService>();
                foreach (var id in await battleNet.Stale(await postings.ActiveCharacterIds(), RefreshPerRun))
                {
                    try { await battleNet.RefreshPvp(id); }
                    catch (Exception ex) when (ex is Models.LfgException or BlizzardUnavailableException)
                    {
                        logger.LogInformation("Couldn't refresh LFG character {CharacterId}: {Reason}", id, ex.Message);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "LFG maintenance run failed");
            }
        }
    }
}
