namespace ArenaBoost.Server.Services;

// every 10 minutes: settles PayPal payments left hanging and retries unpaid payouts. A restart or a lost connection can leave one half done
public class PayoutWorker(IServiceScopeFactory scopes, IConnectGateway stripe, ILogger<PayoutWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<PayPalService>().SyncAll();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The PayPal check failed; trying again in 10 minutes");
                }
                if (!stripe.Enabled) continue;
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<PayoutService>().PayAllWaiting(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The payout pass failed; trying again in 10 minutes");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the site is shutting down
        }
    }
}
