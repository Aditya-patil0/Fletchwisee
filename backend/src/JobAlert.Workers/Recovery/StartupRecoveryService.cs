using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Recovery;

/// <summary>
/// Runs once at startup, before the workers: applies migrations, then repairs
/// notification_schedule rows left in a bad state by a crash or downtime.
/// If it throws, the host does not start.
/// </summary>
/// <remarks>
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
            "Startup recovery done: {Reset} reset, {Failed} failed, {Skipped} skipped",
            result.Reset, result.Failed, result.Skipped);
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

        await transaction.CommitAsync(ct);

        return new RecoveryResult(reset, failed, skipped);
    }
}
