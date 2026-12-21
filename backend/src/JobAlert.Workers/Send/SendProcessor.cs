using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Send;

public sealed record SendBatchResult(int Claimed, int Sent, int Retried, int Failed)
{
    public static readonly SendBatchResult None = new(0, 0, 0, 0);
}

/// <summary>
/// The work of W3: claim a batch of "ready" deliveries (Queue 2), render, send, record the result.
/// Scoped, because it uses the DbContext. <see cref="SendWorker"/> only owns the timer.
/// </summary>
public sealed class SendProcessor
{
    private readonly AppDbContext _db;
    private readonly IEmailTemplateRenderer _renderer;
    private readonly IEmailSender _sender;
    private readonly SendOptions _send;
    private readonly EmailOptions _email;
    private readonly UnsubscribeLinks _unsubscribe;
    private readonly ILogger<SendProcessor> _logger;

    public SendProcessor(
        AppDbContext db,
        IEmailTemplateRenderer renderer,
        IEmailSender sender,
        IOptions<SendOptions> send,
        IOptions<EmailOptions> email,
        UnsubscribeLinks unsubscribe,
        ILogger<SendProcessor> logger)
    {
        _db = db;
        _renderer = renderer;
        _sender = sender;
        _send = send.Value;
        _email = email.Value;
        _unsubscribe = unsubscribe;
        _logger = logger;
    }

    /// <summary>
    /// Sends batch after batch until nothing is due or the daily limit is used, so many users are served within
    /// <see cref="SendOptions.MaxAgeHours"/>. Stops early when a whole batch only got errors that pass: the provider is
    /// down, and the next run tries again.
    /// </summary>
    public async Task<SendBatchResult> ProcessAllAsync(CancellationToken ct)
    {
        var total = SendBatchResult.None;
        while (true)
        {
            var batch = await ProcessBatchAsync(ct);
            total = new SendBatchResult(total.Claimed + batch.Claimed, total.Sent + batch.Sent, total.Retried + batch.Retried, total.Failed + batch.Failed);
            if (batch.Claimed < _send.BatchSize || batch.Sent + batch.Failed == 0) return total;
        }
    }

    public async Task<SendBatchResult> ProcessBatchAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_email.FromAddress) || string.IsNullOrWhiteSpace(_email.MessageIdDomain))
        {
            _logger.LogWarning("Email:FromAddress or Email:MessageIdDomain is not set; the send worker is idle");
            return SendBatchResult.None;
        }
        // Every email must carry a working unsubscribe link, which starts with the site's address.
        if (!_unsubscribe.IsConfigured)
        {
            _logger.LogWarning("App:PublicUrl is not set, so emails could not carry an unsubscribe link; the send worker is idle");
            return SendBatchResult.None;
        }

        // Provider cap over a rolling 24 hours. Rows over the cap stay "ready" and use no attempt.
        var sentLast24H = await _db.EmailDeliveries
            .CountAsync(d => d.SentAt > DateTimeOffset.UtcNow.AddHours(-24), ct);
        var limit = Math.Min(_send.BatchSize, _send.DailyLimit - sentLast24H);
        if (limit <= 0)
        {
            _logger.LogInformation("Send: daily limit {Limit} reached ({Sent} sent in 24h), nothing claimed",
                _send.DailyLimit, sentLast24H);
            return SendBatchResult.None;
        }

        // When there are more emails than the limit allows, those with jobs go before "no new jobs", and paid plans first.
        var ids = await _db.Database.SqlQuery<long>($"""
            UPDATE email_deliveries SET status = 'sending', locked_at = now(), attempts = attempts + 1
            WHERE id IN (SELECT id FROM email_deliveries
                         WHERE status = 'ready' AND next_attempt_at <= now()
                         ORDER BY (total_matches = 0), (plan_code = 'free'), next_attempt_at LIMIT {limit} FOR UPDATE SKIP LOCKED)
            RETURNING id AS "Value"
            """).ToListAsync(ct);

        int sent = 0, retried = 0, failed = 0, started = 0;
        try
        {
            foreach (var id in ids)
            {
                started++;
                switch (await ProcessOneAsync(id, ct))
                {
                    case Result.Sent: sent++; break;
                    case Result.Retried: retried++; break;
                    case Result.Failed: failed++; break;
                }

                if (_send.RatePerSec > 0)
                    await Task.Delay(1000 / _send.RatePerSec, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Host shutdown. The row in progress was given back where it stopped; these were never started.
            await GiveBackAsync(ids.Skip(started).ToList());
            throw;
        }

        return new SendBatchResult(ids.Count, sent, retried, failed);
    }

    private enum Result { Skipped, Sent, Retried, Failed }

    private async Task<Result> ProcessOneAsync(long id, CancellationToken ct)
    {
        EmailDelivery? delivery = null;
        try
        {
            var row = await _db.EmailDeliveries.AsNoTracking()
                .Where(d => d.Id == id && d.Status == "sending")
                .Select(d => new
                {
                    Delivery = d,
                    Stale = d.QueuedAt < DateTimeOffset.UtcNow.AddHours(-_send.MaxAgeHours),
                })
                .FirstOrDefaultAsync(ct);
            if (row is null) return Result.Skipped;
            delivery = row.Delivery;

            // Step 2: pre-send checks.
            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == delivery.UserId, ct);
            var dropReason =
                row.Stale ? $"Dropped: prepared more than {_send.MaxAgeHours}h ago"
                : user is null || !user.IsActive ? "Dropped: user is inactive"
                : user.UnsubscribedAt is not null ? "Dropped: user unsubscribed"
                : !user.AlertsEnabled ? "Dropped: user paused alerts"
                : null;
            if (dropReason is not null || user is null)
                return await FailAndReleaseAsync(id, dropReason ?? "Dropped: user missing");

            var jobs = await (
                from udj in _db.UserJobDeliveries
                where udj.DeliveryId == id
                orderby udj.Position
                join j in _db.Jobs on udj.JobId equals j.Id
                join c in _db.Companies on j.CompanyId equals c.Id
                select new EmailJobItem(c.Name, j.Title, j.Location, j.WorkMode, j.PostedAt, j.Url, j.Source))
                .AsNoTracking().ToListAsync(ct);
            // An email without jobs is on purpose when nothing matched (see Prepare:SendWhenNoJobs). One that should
            // have jobs but lost them is a mistake.
            if (jobs.Count == 0 && (delivery.JobCount > 0 || delivery.TotalMatches > 0))
                return await FailAndReleaseAsync(id, "Failed: delivery has no jobs");

            // Step 3: render and build the Message-ID.
            RenderedEmail rendered;
            try
            {
                rendered = _renderer.Render(new EmailTemplateModel(
                    delivery.PlanCode, user.FullName, delivery.SlotType, delivery.TotalMatches, jobs,
                    _unsubscribe.PageUrl(user.Id), _unsubscribe.PlansUrl, _unsubscribe.JobsUrl));
            }
            catch (ArgumentException ex)
            {
                return await FailAndReleaseAsync(id, $"Failed: {ex.Message}");
            }

            var messageId = MessageIdFactory.Create(
                delivery.Id, delivery.UserId, delivery.SlotType, delivery.LocalDate, _email.MessageIdDomain);

            // Step 4: send.
            var result = await _sender.SendAsync(
                new OutgoingEmail(user.Email, user.FullName, rendered.Subject, rendered.HtmlBody, rendered.TextBody, messageId,
                    _unsubscribe.OneClickUrl(user.Id)), ct);

            return result.Outcome switch
            {
                SendOutcome.Accepted => await MarkSentAsync(id, messageId),
                SendOutcome.Permanent => await FailAndReleaseAsync(id, result.Error ?? "Permanent error"),
                _ => await RetryOrFailAsync(id, delivery.Attempts, result.Error ?? "Transient error"),
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Host shutdown mid-send: give the row and the attempt back so the next run picks it up.
            await GiveBackAsync([id]);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Send: unexpected error for delivery {DeliveryId}", id);
            try
            {
                return await RetryOrFailAsync(id, delivery?.Attempts ?? _send.MaxAttempts, $"{ex.GetType().Name}: {ex.Message}");
            }
            catch (Exception inner)
            {
                _logger.LogError(inner, "Send: could not record the error for delivery {DeliveryId}; recovery will repair it", id);
                return Result.Skipped;
            }
        }
    }

    /// <summary>Puts claimed rows back in the queue with their attempt, so the next start sends them at once.</summary>
    private async Task GiveBackAsync(List<long> ids)
    {
        if (ids.Count == 0) return;
        try
        {
            await _db.EmailDeliveries.Where(d => ids.Contains(d.Id) && d.Status == "sending")
                .ExecuteUpdateAsync(set => set
                    .SetProperty(d => d.Status, "ready")
                    .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                    .SetProperty(d => d.Attempts, d => (short)(d.Attempts - 1)), CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Send: could not give {Count} emails back; recovery will repair them", ids.Count);
        }
    }

    // Step 5a.
    private async Task<Result> MarkSentAsync(long id, string messageId)
    {
        // CancellationToken.None: the email is already out, so the row must record it even during shutdown.
        await _db.EmailDeliveries.Where(d => d.Id == id && d.Status == "sending")
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "sent")
                .SetProperty(d => d.ProviderMessageId, messageId)
                .SetProperty(d => d.SentAt, DateTimeOffset.UtcNow)
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, (string?)null), CancellationToken.None);
        return Result.Sent;
    }

    // Steps 5b and 5c (attempts used).
    private async Task<Result> RetryOrFailAsync(long id, int attempts, string error)
    {
        if (attempts >= _send.MaxAttempts)
            return await FailAndReleaseAsync(id, $"Gave up after {attempts} attempts: {error}");

        var minutes = _send.BackoffMinutesFor(attempts);
        await _db.EmailDeliveries.Where(d => d.Id == id && d.Status == "sending")
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "ready")
                .SetProperty(d => d.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(minutes))
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, error), CancellationToken.None);
        _logger.LogWarning("Send: delivery {DeliveryId} attempt {Attempt} failed, retry in {Minutes} min: {Error}",
            id, attempts, minutes, error);
        return Result.Retried;
    }

    // Step 5c: failed for good. The jobs are released so they can go out at the next slot.
    private async Task<Result> FailAndReleaseAsync(long id, string error)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(CancellationToken.None);
        await _db.EmailDeliveries.Where(d => d.Id == id && d.Status == "sending")
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, "failed")
                .SetProperty(d => d.LockedAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, error), CancellationToken.None);
        await _db.UserJobDeliveries.Where(u => u.DeliveryId == id).ExecuteDeleteAsync(CancellationToken.None);
        await tx.CommitAsync(CancellationToken.None);
        _logger.LogWarning("Send: delivery {DeliveryId} failed and its jobs were released: {Error}", id, error);
        return Result.Failed;
    }
}
