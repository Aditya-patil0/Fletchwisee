using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers.Billing;

/// <summary>
/// Sends payment receipts once a minute. The work is in <see cref="PaymentReceipts"/>; a minute is soon enough for a
/// receipt and costs one small query when there is nothing to send.
/// </summary>
public class ReceiptWorker(IServiceScopeFactory scopeFactory, ILogger<ReceiptWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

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
            var sent = await scope.ServiceProvider.GetRequiredService<PaymentReceipts>().RunAsync(ct);
            if (sent > 0) logger.LogInformation("Receipts: {Count} sent", sent);
            var told = await scope.ServiceProvider.GetRequiredService<PaymentFailureNotices>().RunAsync(ct);
            if (told > 0) logger.LogInformation("Failed payment notices: {Count} sent", told);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Receipts failed; trying again in a minute");
        }
    }
}
