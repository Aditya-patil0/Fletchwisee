using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Housekeeping;

/// <summary>What one cleanup run deleted, per table.</summary>
public sealed record CleanupResult(int ClosedJobs, int Emails, int FetchRuns, int AuditEntries, int WebhookEvents, int AdminAlerts = 0, int Companies = 0, int Otps = 0)
{
    public int Total => ClosedJobs + Emails + FetchRuns + AuditEntries + WebhookEvents + AdminAlerts + Companies + Otps;
}

/// <summary>
/// Deletes rows that are no longer needed, so the tables that grow every day stay small. Each table is deleted in
/// batches of <see cref="CleanupOptions.BatchSize"/>, oldest ids first, so a large backlog never holds long locks.
/// </summary>
/// <remarks>
/// Safe to run on several instances at once: each statement deletes only rows that still match, so a second run
/// finds nothing. The cut-off uses the app clock, not the database clock; a few seconds do not matter for days.
/// Deleting a job also deletes its role matches and the record that it was emailed (cascades). That record only
/// stops a job being emailed twice, and a job this old is long past the prepare worker's window.
/// </remarks>
public sealed class DataCleanup(AppDbContext db, IOptions<CleanupOptions> options, TimeProvider clock, ILogger<DataCleanup> logger)
{
    /// <summary>The email statuses that are final; queued or sending emails are never deleted.</summary>
    private static readonly string[] FinalEmailStatuses = ["sent", "failed", "bounced", "complained"];

    public async Task<CleanupResult> RunAsync(CancellationToken ct)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var batch = Math.Max(1, o.BatchSize);

        var jobs = o.ClosedJobDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.ClosedJobDays);
            var ids = db.Jobs
                .Where(j => !j.IsActive && j.LastSeenAt < cutoff && !db.UserJobs.Any(u => u.JobId == j.Id))
                .OrderBy(j => j.Id).Take(batch).Select(j => j.Id);
            return db.Jobs.Where(j => ids.Contains(j.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        // Companies that a job search API brought and that have no job left. One an admin switched off or gave a type
        // stays, because the API would otherwise bring it back without that.
        var companies = o.ClosedJobDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.ClosedJobDays);
            var ids = db.Companies
                .Where(c => c.AtsType == Company.FromApi && c.IsActive && c.CompanyTypeId == CompanyType.OtherId
                            && c.UpdatedAt < cutoff && !db.Jobs.Any(j => j.CompanyId == c.Id))
                .OrderBy(c => c.Id).Take(batch).Select(c => c.Id);
            return db.Companies.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        var emails = o.EmailDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.EmailDays);
            var ids = db.EmailDeliveries
                .Where(e => e.QueuedAt < cutoff && FinalEmailStatuses.Contains(e.Status))
                .OrderBy(e => e.Id).Take(batch).Select(e => e.Id);
            return db.EmailDeliveries.Where(e => ids.Contains(e.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        var runs = o.FetchRunDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.FetchRunDays);
            var ids = db.FetchRuns
                .Where(r => r.StartedAt < cutoff && r.Status != "running")
                .OrderBy(r => r.Id).Take(batch).Select(r => r.Id);
            return db.FetchRuns.Where(r => ids.Contains(r.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        var audit = o.AuditDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.AuditDays);
            var ids = db.AuditLogs.Where(a => a.CreatedAt < cutoff).OrderBy(a => a.Id).Take(batch).Select(a => a.Id);
            return db.AuditLogs.Where(a => ids.Contains(a.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        var hooks = o.WebhookEventDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.WebhookEventDays);
            var ids = db.WebhookEvents.Where(w => w.ReceivedAt < cutoff).OrderBy(w => w.Id).Take(batch).Select(w => w.Id);
            return db.WebhookEvents.Where(w => ids.Contains(w.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        var sentAlerts = o.AdminAlertDays <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var cutoff = now.AddDays(-o.AdminAlertDays);
            var ids = db.AdminAlerts.Where(a => a.SentAt < cutoff).OrderBy(a => a.Id).Take(batch).Select(a => a.Id);
            return db.AdminAlerts.Where(a => ids.Contains(a.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        // Confirmation codes: expired ones, once nobody can still be unlocked by them.
        var otps = o.OtpHours <= 0 ? 0 : await InBatchesAsync(() =>
        {
            var expired = now.AddHours(-o.OtpHours);
            var unlockEnded = now.AddMinutes(-o.OtpFlagMinutes);
            var ids = db.OtpChallenges
                .Where(c => c.ExpiresAt < expired && (c.VerifiedAt == null || c.VerifiedAt < unlockEnded))
                .OrderBy(c => c.CreatedAt).Take(batch).Select(c => c.Id);
            return db.OtpChallenges.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync(ct);
        }, batch);

        // Deleting an account clears the user's name and email from the activity log. This catches accounts deleted
        // before that was built, and an entry written while the account was being deleted.
        var cleared = await db.AuditLogs
            .Where(a => a.EntityType == "user" && (a.BeforeJson != null || a.AfterJson != null)
                        && !db.Users.Any(u => u.Id.ToString() == a.EntityId))
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.BeforeJson, (string?)null)
                .SetProperty(a => a.AfterJson, (string?)null), ct);
        if (cleared > 0) logger.LogInformation("Cleanup cleared {Count} activity entries of deleted accounts", cleared);

        var result = new CleanupResult(jobs, emails, runs, audit, hooks, sentAlerts, companies, otps);
        if (result.Total > 0)
            logger.LogInformation(
                "Cleanup deleted {Jobs} closed jobs, {Emails} emails, {Runs} fetch runs, {Audit} activity entries, {Hooks} webhook ids, {Alerts} admin alerts, {Companies} companies without jobs, {Otps} confirmation codes",
                jobs, emails, runs, audit, hooks, sentAlerts, companies, otps);
        return result;
    }

    /// <summary>Runs one batched delete until a batch comes back short, and returns the rows deleted.</summary>
    private static async Task<int> InBatchesAsync(Func<Task<int>> deleteBatch, int batch)
    {
        var total = 0;
        int deleted;
        do
        {
            deleted = await deleteBatch();
            total += deleted;
        }
        while (deleted == batch);
        return total;
    }
}
