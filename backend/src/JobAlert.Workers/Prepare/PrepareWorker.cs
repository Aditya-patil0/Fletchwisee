using JobAlert.Workers.Recovery;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Prepare;

/// <summary>
/// W2, the prepare worker. Owns only the timer; the work is in <see cref="PrepareProcessor"/>.
/// </summary>
/// <remarks>
/// Reads Queue 1 (notification_schedule) and writes Queue 2 (email_deliveries, status ready).
/// Trigger: once at startup, then every <see cref="PrepareOptions.IntervalSec"/> (60 s). It then runs batch
/// after batch until no row is due.
///
/// Several instances can run together: each row is claimed by only one of them. Rows left
/// in "processing" by a crash are repaired first in every run, once they are locked for 15 minutes (statements A and B).
/// </remarks>
public class PrepareWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PrepareOptions _options;
    private readonly ILogger<PrepareWorker> _logger;

    public PrepareWorker(IServiceScopeFactory scopeFactory, IOptions<PrepareOptions> options, ILogger<PrepareWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PrepareWorker started, running every {Seconds}s", _options.IntervalSec);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.IntervalSec));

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

    /// <summary>Runs batch after batch until no row is due. They share one processor, and so its list of jobs.</summary>
    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<StuckWorkRepair>().RepairSchedulesAsync(ct);
            var processor = scope.ServiceProvider.GetRequiredService<PrepareProcessor>();
            while (true)
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var r = await processor.ProcessBatchAsync(ct);
                if (r.Claimed == 0) return;
                _logger.LogInformation(
                    "Prepare batch: {Claimed} claimed, {Prepared} prepared ({Empty} without jobs), {NoJobs} skipped: no jobs, {Inactive} inactive, "
                    + "{Duplicates} already prepared, {Errors} errors in {Ms:F0} ms",
                    r.Claimed, r.Prepared, r.Empty, r.NoJobs, r.Inactive, r.Duplicates, r.Errors,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Prepare run failed; will try again at the next interval");
        }
    }
}
