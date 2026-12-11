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
/// Trigger: once at startup, then every <see cref="PrepareOptions.IntervalSec"/> (60 s). A full batch means
/// more rows may be waiting, so it runs again at once, until the queue is empty.
///
/// Several instances can run together: rows are claimed with FOR UPDATE SKIP LOCKED. Rows left in
/// "processing" by a crash are repaired by recovery statements A and B.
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
                while (await RunOnceAsync(stoppingToken)) { }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }

    /// <summary>Runs one batch. Returns true if it was full, so there may be more to do.</summary>
    private async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var r = await scope.ServiceProvider.GetRequiredService<PrepareProcessor>().ProcessBatchAsync(ct);
            if (r.Claimed > 0)
                _logger.LogInformation(
                    "Prepare run: {Claimed} claimed, {Prepared} prepared, {NoJobs} skipped: no jobs, {Inactive} inactive, "
                    + "{Duplicates} already prepared, {Errors} errors in {Ms:F0} ms",
                    r.Claimed, r.Prepared, r.NoJobs, r.Inactive, r.Duplicates, r.Errors,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return r.Claimed >= _options.BatchSize;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Prepare run failed; will try again at the next interval");
            return false;
        }
    }
}
