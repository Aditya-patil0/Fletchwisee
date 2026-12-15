using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Recovery;

/// <summary>
/// Recovery statements A, B and D: gives back rows that a crashed worker had claimed. A row counts as stuck once it is
/// locked for longer than <see cref="RecoveryOptions.StuckAfterMinutes"/>, so a row another instance works on is safe.
/// </summary>
/// <remarks>
/// Runs at startup, and before every run of the worker that owns the queue. At startup alone is not enough: after a
/// quick restart the rows are not old enough yet, and they would wait for the next restart. A worker does one thing at
/// a time, so it never repairs its own batch.
/// </remarks>
public sealed class StuckWorkRepair(AppDbContext db, IOptions<RecoveryOptions> options, ILogger<StuckWorkRepair> logger)
{
    private readonly RecoveryOptions _options = options.Value;

    /// <summary>Queue 1. Returns how many schedule rows went back to pending (A) and how many failed (B).</summary>
    public async Task<(int Reset, int Failed)> RepairSchedulesAsync(CancellationToken ct)
    {
        var maxAttempts = (short)_options.MaxAttempts;
        var stuck = db.NotificationSchedules.Where(s =>
            s.Status == "processing" && s.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-_options.StuckAfterMinutes));

        // A) Attempts left: back to the queue. next_run_at is kept on purpose, so statement C can still judge how
        //    overdue the row is.
        var reset = await stuck.Where(s => s.Attempts < maxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, "pending")
                .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                .SetProperty(s => s.LastError, "Recovered after crash")
                .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

        // B) Attempts used. W1 plans the row again for its next slot.
        var failed = await stuck.Where(s => s.Attempts >= maxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, "failed")
                .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                .SetProperty(s => s.LastError, "Attempts exhausted after crash")
                .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

        if (reset + failed > 0)
            logger.LogWarning("Recovered stuck schedule rows: {Reset} back in the queue, {Failed} failed", reset, failed);
        return (reset, failed);
    }

    /// <summary>
    /// Queue 2 (D). Returns how many emails went back to ready, how many failed, and how many job links of the failed
    /// ones were released, so the jobs can go out at the next slot.
    /// </summary>
    public async Task<(int Reset, int Failed, int JobsReleased)> RepairEmailsAsync(CancellationToken ct)
    {
        var maxAttempts = (short)_options.EmailMaxAttempts;
        var stuck = db.EmailDeliveries.Where(d =>
            d.Status == "sending" && d.LockedAt < DateTimeOffset.UtcNow.AddMinutes(-_options.StuckAfterMinutes));

        // Attempts left: due now. The crashed attempt stays counted.
        var reset = await stuck.Where(d => d.Attempts < maxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "ready")
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.NextAttemptAt, DateTimeOffset.UtcNow)
                .SetProperty(d => d.Error, "Recovered after crash"), ct);

        // Attempts used: the job links go first, while the rows can still be found by their status. Both steps are in
        // one transaction: the caller's, or one of its own.
        var exhausted = stuck.Where(d => d.Attempts >= maxAttempts);
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var released = await db.UserJobDeliveries.Where(u => exhausted.Any(d => d.Id == u.DeliveryId)).ExecuteDeleteAsync(ct);
        var failed = await exhausted
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "failed")
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, "Attempts exhausted after crash"), ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        if (reset + failed > 0)
            logger.LogWarning("Recovered stuck emails: {Reset} back in the queue, {Failed} failed", reset, failed);
        return (reset, failed, released);
    }
}
