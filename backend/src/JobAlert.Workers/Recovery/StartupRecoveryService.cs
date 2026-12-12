using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Recovery;

/// <summary>
/// W0. Runs once at startup, before the workers: applies migrations, then repairs rows left
/// in a bad state by a crash or downtime in both queues. If it throws, the host does not start.
/// </summary>
/// <remarks>
/// Statements, in one transaction (thresholds from RecoveryOptions):
///  A to C) notification_schedule (Queue 1): stuck rows, exhausted rows, stale rows.
///  D) Stuck emails: email_deliveries "sending" with locked_at older than StuckAfterMinutes.
///     attempts &lt; EmailMaxAttempts goes back to "ready" (due now); otherwise "failed", and that delivery's
///     user_job_deliveries rows are deleted so the jobs can go out at the next slot.
///  E) Stale emails: "ready" with queued_at older than StaleAfterHours becomes "failed" and the jobs are
///     released (a late "morning" email is worse than none). Runs after D, so a stuck email that is also stale fails.
///  F) Orphan fetch runs.
///
/// Each repair is one set-based UPDATE (ExecuteUpdateAsync), so no rows are loaded
/// into memory. Npgsql translates DateTimeOffset.UtcNow to the database's now(), so
/// the database clock is used, not the app clock. All statements are idempotent.
/// </remarks>
public sealed class StartupRecoveryService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RecoveryOptions _options;
    private readonly ILogger<StartupRecoveryService> _logger;

    public StartupRecoveryService(
        IServiceScopeFactory scopeFactory,
        IOptions<RecoveryOptions> options,
        ILogger<StartupRecoveryService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync(cancellationToken);

        var result = await RecoverAsync(db, cancellationToken);

        _logger.LogInformation(
            "Startup recovery done: {Reset} reset, {Failed} failed, {Skipped} skipped, {OrphanRuns} orphan fetch runs, "
            + "{EmailsReset} stuck emails reset, {EmailsFailed} stuck emails failed, {EmailsStale} stale emails failed, "
            + "{JobsReleased} job links released",
            result.Reset, result.Failed, result.Skipped, result.OrphanRuns,
            result.EmailsReset, result.EmailsFailed, result.EmailsStale, result.JobsReleased);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task<RecoveryResult> RecoverAsync(AppDbContext db, CancellationToken ct)
    {
        var maxAttempts = (short)_options.MaxAttempts;
        var stuckMinutes = _options.StuckAfterMinutes;
        var staleHours = _options.StaleAfterHours;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Order matters: reset, then fail exhausted, then skip stale.

        // A) Stuck with attempts left: back to the queue. next_run_at is kept on purpose,
        //    so statement C can still judge how overdue the row is.
        var reset = await db.NotificationSchedules
            .Where(s => s.Status == "processing"
                        && s.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-stuckMinutes)
                        && s.Attempts < maxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, "pending")
                .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                .SetProperty(s => s.LastError, "Recovered after crash")
                .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

        // B) Stuck with attempts exhausted.
        var failed = await db.NotificationSchedules
            .Where(s => s.Status == "processing"
                        && s.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-stuckMinutes)
                        && s.Attempts >= maxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, "failed")
                .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                .SetProperty(s => s.LastError, "Attempts exhausted after crash")
                .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

        // C) Stale pending rows (includes rows just recovered by A). Skipped, not sent late.
        var skipped = await db.NotificationSchedules
            .Where(s => s.Status == "pending"
                        && s.NextRunAt < DateTimeOffset.UtcNow.AddHours(-staleHours))
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, "idle")
                .SetProperty(s => s.NextRunAt, (DateTimeOffset?)null)
                .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                .SetProperty(s => s.LastError, "Skipped: overdue more than threshold")
                .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

        // D) Stuck emails (W3 crashed after the claim). Attempts left: back to the queue, due now.
        //    The crashed attempt stays counted.
        var emailMaxAttempts = (short)_options.EmailMaxAttempts;
        var emailsReset = await db.EmailDeliveries
            .Where(d => d.Status == "sending"
                        && d.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-stuckMinutes)
                        && d.Attempts < emailMaxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "ready")
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.NextAttemptAt, DateTimeOffset.UtcNow)
                .SetProperty(d => d.Error, "Recovered after crash"), ct);

        // D) Stuck with attempts used: fail it. The job links go first, while the rows can still be found
        //    by their status; both steps are in this transaction.
        var jobsReleased = await db.UserJobDeliveries
            .Where(u => db.EmailDeliveries.Any(d => d.Id == u.DeliveryId
                                                    && d.Status == "sending"
                                                    && d.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-stuckMinutes)
                                                    && d.Attempts >= emailMaxAttempts))
            .ExecuteDeleteAsync(ct);
        var emailsFailed = await db.EmailDeliveries
            .Where(d => d.Status == "sending"
                        && d.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-stuckMinutes)
                        && d.Attempts >= emailMaxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "failed")
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, "Attempts exhausted after crash"), ct);

        // E) Stale emails (includes rows just reset by D): failed and released, not sent late.
        jobsReleased += await db.UserJobDeliveries
            .Where(u => db.EmailDeliveries.Any(d => d.Id == u.DeliveryId
                                                    && d.Status == "ready"
                                                    && d.QueuedAt < DateTimeOffset.UtcNow.AddHours(-staleHours)))
            .ExecuteDeleteAsync(ct);
        var emailsStale = await db.EmailDeliveries
            .Where(d => d.Status == "ready"
                        && d.QueuedAt < DateTimeOffset.UtcNow.AddHours(-staleHours))
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "failed")
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, $"Dropped: prepared more than {staleHours}h ago"), ct);

        // F) Orphan fetch runs: still "running" long after they started, so the fetch worker can retry the slot.
        //    finished_at stays empty: the run never finished.
        var orphanRuns = await db.FetchRuns
            .Where(r => r.Status == "running"
                        && r.StartedAt < DateTimeOffset.UtcNow.AddHours(-_options.OrphanRunAfterHours))
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.Status, "failed")
                .SetProperty(r => r.ErrorSummary, "Recovered after crash: the run did not finish"), ct);

        await transaction.CommitAsync(ct);

        return new RecoveryResult(reset, failed, skipped, orphanRuns, emailsReset, emailsFailed, emailsStale, jobsReleased);
    }
}
