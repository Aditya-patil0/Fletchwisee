using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Fetch;

/// <summary>
/// W1, the fetch worker. Owns only the timer; the work is in <see cref="FetchProcessor"/>.
/// </summary>
/// <remarks>
/// Trigger: once at startup, then every <see cref="FetchOptions.CheckIntervalSec"/> (60 s) a check asks
/// "is a slot due that has no completed or running fetch_runs row today?". That survives restarts: if the app
/// was down at 06:00 and starts at 06:20 it still runs the morning fetch, up to
/// <see cref="FetchOptions.MaxLatenessHours"/>.
///
/// The processor then takes pg_try_advisory_lock (one run at a time across instances) and runs steps 1 to 9:
/// insert the fetch_runs row, fetch every active company from Greenhouse (<see cref="Core.Jobs.IJobSource"/>),
/// upsert jobs, mark vanished jobs inactive, update each company, store job_roles for new jobs, close the run,
/// and plan the slot (notification_schedule idle or failed to pending) for W2.
///
/// One company failing never stops the run. If all fail the run is failed and the slot is not planned.
/// A crash mid-run is cleaned up by recovery statement F, or by the next run, which holds the lock and so
/// knows that any row still "running" is orphaned.
/// </remarks>
public class FetchWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly FetchOptions _options;
    private readonly ILogger<FetchWorker> _logger;

    public FetchWorker(IServiceScopeFactory scopeFactory, IOptions<FetchOptions> options, ILogger<FetchWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("FetchWorker started, checking for a due slot every {Seconds}s", _options.CheckIntervalSec);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.CheckIntervalSec));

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
            using var scope = _scopeFactory.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<FetchProcessor>();
            await processor.RunDueSlotAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fetch check failed; will try again at the next interval");
        }
    }
}
