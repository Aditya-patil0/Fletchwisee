using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers.Prepare;

/// <summary>
/// W2, the prepare worker. Not implemented yet; this documents the planned behaviour.
/// </summary>
/// <remarks>
/// Reads Queue 1 (notification_schedule) and writes Queue 2 (email_deliveries, status ready).
/// Trigger: every <see cref="PrepareOptions.IntervalSec"/>; if a claimed batch was full, loop again at once.
///
/// Claim (raw SQL, Database.SqlQueryRaw):
///   UPDATE notification_schedule SET status='processing', locked_at=now(), attempts=attempts+1
///   WHERE id IN (SELECT id ... WHERE status='pending' AND next_run_at &lt;= now()
///                ORDER BY next_run_at LIMIT BatchSize FOR UPDATE SKIP LOCKED)
///   RETURNING id, user_id, slot_type;
///
/// For each claimed row:
///  1. Load user, plan and preferences. Inactive, unsubscribed or alerts off: schedule back to idle, stop.
///  2. cutoff = GREATEST(last delivered job's first_seen_at, now() - CutoffHours).
///  3. Match query (AsNoTracking): user_roles -> job_roles -> jobs -> companies, restricted to the user's
///     company types, NOT EXISTS user_job_deliveries, plus the optional filters (work mode, location,
///     salary, excluded keywords).
///  4. No jobs: schedule idle, no email, log "skipped: no jobs".
///  5. Plan limit: free keeps the first 4 (newest first), others keep all. Store total_matches.
///  6. One transaction: insert email_deliveries (ready, next_attempt_at = now(), plan_code, job_count,
///     total_matches), insert user_job_deliveries with position, set the schedule row idle.
///  7. Unique key (user_id, slot_type, local_date) hit: already prepared, set the schedule row idle.
///
/// Failures: an exception rolls the transaction back and sets the row to pending with
/// next_run_at = now() + backoff (1, 5, 15 min). After 3 attempts the row becomes failed.
/// A crash mid-claim is handled by recovery statements A and B.
/// </remarks>
public class PrepareWorker : BackgroundService
{
    private readonly ILogger<PrepareWorker> _logger;

    public PrepareWorker(ILogger<PrepareWorker> logger) => _logger = logger;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PrepareWorker started (not implemented yet)");
        return Task.CompletedTask;
    }
}
