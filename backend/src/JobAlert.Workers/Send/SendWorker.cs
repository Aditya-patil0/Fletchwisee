using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers.Send;

/// <summary>
/// W3, the send worker. Not implemented yet; this documents the planned behaviour.
/// </summary>
/// <remarks>
/// Reads Queue 2 (email_deliveries, the outbox) and sends through IEmailSender.
/// Trigger: every <see cref="SendOptions.IntervalSec"/>, batch of <see cref="SendOptions.BatchSize"/>,
/// throttled to <see cref="SendOptions.RatePerSec"/>.
///
/// Claim (raw SQL, Database.SqlQueryRaw):
///   UPDATE email_deliveries SET status='sending', locked_at=now(), attempts=attempts+1
///   WHERE id IN (SELECT id ... WHERE status='ready' AND next_attempt_at &lt;= now()
///                ORDER BY next_attempt_at LIMIT BatchSize FOR UPDATE SKIP LOCKED)
///   RETURNING id;
///
/// For each claimed row:
///  1. Load the delivery, its jobs (user_job_deliveries joined to jobs, ordered by position) and the user.
///  2. Pre-send checks: user unsubscribed or deactivated, or email older than 3 h: mark failed with the
///     reason and release the jobs (delete this delivery's user_job_deliveries rows).
///  3. Render by plan_code. Free: 4 jobs plus "total_matches - job_count more, upgrade". Pro and premium:
///     full list. Add the signed unsubscribe link and the List-Unsubscribe header.
///  4. Call the provider, passing the delivery id as an idempotency key if supported.
///  5a. Accepted: sent, provider_message_id, sent_at.
///  5b. Transient error (timeout, 429, 5xx): ready, next_attempt_at = now() + backoff (1, 5, 15 min), error saved.
///  5c. Permanent error (invalid address) or attempts used: failed, release the jobs so they can go out
///      at the next slot, alert the admin.
///
/// Bounces and complaints are handled by an API webhook, not by this worker. A crash between the
/// provider accepting the email and step 5a can cause one duplicate; that is accepted over a lost email.
/// Stuck "sending" rows are repaired by recovery statement D.
/// </remarks>
public class SendWorker : BackgroundService
{
    private readonly ILogger<SendWorker> _logger;

    public SendWorker(ILogger<SendWorker> logger) => _logger = logger;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SendWorker started (not implemented yet)");
        return Task.CompletedTask;
    }
}
