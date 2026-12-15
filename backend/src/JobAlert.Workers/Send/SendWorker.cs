using JobAlert.Workers.Recovery;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Send;

/// <summary>
/// W3, the send worker. Owns only the timer; the work is in <see cref="SendProcessor"/>.
/// </summary>
/// <remarks>
/// Reads Queue 2 (email_deliveries, the outbox) and sends through IEmailSender (Brevo SMTP).
/// Trigger: once at startup, then every <see cref="SendOptions.IntervalSec"/> (150 s). One batch per run,
/// no immediate re-loop, so the database and the SMTP relay get a rest between runs.
///
/// Per run: count what was sent in the last 24 h and claim at most (DailyLimit - sent) rows, up to
/// <see cref="SendOptions.BatchSize"/>, with FOR UPDATE SKIP LOCKED. For each claimed row:
///  1. Load the delivery, its jobs (by position) and the user.
///  2. Pre-send checks: user inactive, unsubscribed or with paused alerts, or prepared more than MaxAgeHours ago: failed, jobs released.
///  3. Render by plan_code and build the Message-ID (hash of the delivery identity).
///  4. Send. 5a accepted: sent. 5b transient: ready with a later next_attempt_at. 5c permanent or
///     MaxAttempts used: failed, jobs released.
///
/// Bounces and complaints are handled by an API webhook, not by this worker. A crash between the provider
/// accepting the email and step 5a can cause one duplicate; the same Message-ID on the retry lets the
/// provider and the recipient's server spot it. Rows left in "sending" by a crash are repaired first in every run,
/// once they are locked for 15 minutes (statement D). A normal stop gives the rest of the batch back itself.
/// </remarks>
public class SendWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SendOptions _options;
    private readonly ILogger<SendWorker> _logger;

    public SendWorker(IServiceScopeFactory scopeFactory, IOptions<SendOptions> options, ILogger<SendWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SendWorker started, running every {Seconds}s", _options.IntervalSec);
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

    private async Task RunOnceAsync(CancellationToken ct)
    {
        var started = DateTimeOffset.UtcNow;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<StuckWorkRepair>().RepairEmailsAsync(ct);
            var processor = scope.ServiceProvider.GetRequiredService<SendProcessor>();
            var r = await processor.ProcessBatchAsync(ct);
            if (r.Claimed > 0)
                _logger.LogInformation(
                    "Send run: {Claimed} claimed, {Sent} sent, {Retried} to retry, {Failed} failed in {Ms} ms",
                    r.Claimed, r.Sent, r.Retried, r.Failed, (DateTimeOffset.UtcNow - started).TotalMilliseconds);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Send run failed; will try again at the next interval");
        }
    }
}
