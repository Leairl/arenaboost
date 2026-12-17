namespace ArenaBoost.Server.Services;

// runs in the background every minute: ends groups nobody finished accepting and matches the queue again (people who
// came back, changed their ratings or range, renewed their membership or were freed by a group falling apart)
public class LfgMaintenance(IServiceScopeFactory scopes, ILogger<LfgMaintenance> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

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
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "LFG maintenance run failed");
            }
        }
    }
}
