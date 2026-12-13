using JobAlert.Infrastructure.Billing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers.Billing;

/// <summary>
/// Ends paid plans whose period is over, once an hour. Razorpay's webhook is the normal way a plan changes; this only
/// catches what a lost webhook leaves behind. The work is in <see cref="SubscriptionExpiry"/>. Reads and writes tables
/// only, like the other workers.
/// </summary>
public class BillingExpiryWorker(IServiceScopeFactory scopeFactory, ILogger<BillingExpiryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var ended = await scope.ServiceProvider.GetRequiredService<SubscriptionExpiry>().RunAsync(ct);
            if (ended > 0) logger.LogInformation("Billing expiry: {Count} paid plans ended", ended);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Billing expiry failed; trying again in an hour");
        }
    }
}
