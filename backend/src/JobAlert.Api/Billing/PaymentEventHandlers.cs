using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Billing;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Billing;

/// <summary>What an event did. <see cref="Changed"/> false means it was ignored, for the reason in <see cref="Note"/>.</summary>
public sealed record EventResult(bool Changed, string? Note = null)
{
    public static readonly EventResult Applied = new(true);
    public static EventResult Ignored(string note) => new(false, note);
}

/// <summary>
/// What each Razorpay event changes. Payments come from hosted payment pages and links, so there is no subscription
/// behind them. A handler only adds or changes tracked rows; <see cref="RazorpayWebhook"/> saves them together with the
/// event's own row.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>payment.captured</c>: the user is the one whose email is the payer's, the plan the one whose price is the
/// amount. The plan runs <see cref="PaymentPageDays"/> days and does not renew.</item>
/// <item><c>payment.failed</c>: stored, never a change of plan, because a plan is only ever given by a capture. The user
/// is told by email and admins by the monitor, both from the stored row.</item>
/// <item><c>refund.*</c>: stored and linked to the payment. Nothing is done to the plan yet.</item>
/// </list>
/// A payment never moves back to a lower <see cref="PaymentStatus.Rank"/>, whatever order the events arrive in.
/// </remarks>
public sealed class PaymentEventHandlers(AppDbContext db, PlanChanger planChanger, ILogger<PaymentEventHandlers> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>How long a plan paid on a hosted payment page lasts. There is no renewal: the user pays again.</summary>
    public const int PaymentPageDays = 30;

    public Task<EventResult> ApplyAsync(string name, JsonElement root, string body, DateTimeOffset? eventAt, CancellationToken ct)
    {
        var payment = WebhookJson.Find(root, "payload", "payment", "entity");
        var refund = WebhookJson.Find(root, "payload", "refund", "entity");
        if (WebhookJson.Find(root, "payload", "subscription", "entity") is not null)
            return Task.FromResult(EventResult.Ignored("Subscriptions are not used"));

        return name switch
        {
            "payment.captured" when payment is { } p => CapturedAsync(p, body, eventAt, ct),
            "payment.failed" when payment is { } p => FailedAsync(p, body, eventAt, ct),
            "refund.created" or "refund.processed" or "refund.failed" or "refund.speed_changed" when refund is { } r =>
                RefundAsync(name, r, body, eventAt, ct),
            _ => Task.FromResult(EventResult.Ignored($"{name} is not used")),
        };
    }

    private async Task<EventResult> CapturedAsync(JsonElement payment, string body, DateTimeOffset? eventAt, CancellationToken ct)
    {
        var paymentId = WebhookJson.Text(payment, "id");
        if (paymentId is null) return EventResult.Ignored("No payment id");
        var stored = await db.Payments.SingleOrDefaultAsync(x => x.ProviderPaymentId == paymentId, ct);
        // Only a failed one is below a capture. Anything else is a repeat under another event id.
        if (stored is not null && PaymentStatus.Rank(stored.Status) >= PaymentStatus.Rank(PaymentStatus.Captured))
            return EventResult.Ignored($"Payment {paymentId} is already stored as {stored.Status}");
        var amount = WebhookJson.Number(payment, "amount");
        if (amount is null or <= 0) return EventResult.Ignored("No amount");

        var email = WebhookJson.Text(payment, "email")?.Trim().ToLowerInvariant();
        var user = email is null ? null : await db.Users.SingleOrDefaultAsync(u => u.Email == email && u.IsActive, ct);
        var plan = await db.Plans.AsNoTracking()
            .Where(p => p.IsActive && p.PriceInr > 0 && p.PriceInr * 100L == amount)
            .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        var apply = user is not null && plan is not null;
        if (!apply)
            logger.LogWarning("Payment {PaymentId} from a payment page was not applied: {Why}", paymentId,
                user is null ? "no user with the payer's email" : "no plan costs this amount");

        var now = DateTimeOffset.UtcNow;
        var paidAt = WebhookJson.Unix(payment, "created_at") ?? now;
        Subscription? record = null;
        if (apply)
        {
            // Paying again while the same plan runs adds a month after it.
            var runsUntil = await db.Subscriptions
                .Where(s => s.UserId == user!.Id && s.PlanId == plan!.Id && s.Status == "cancelled" && s.CurrentPeriodEnd > paidAt)
                .MaxAsync(s => (DateTimeOffset?)s.CurrentPeriodEnd, ct);
            var start = runsUntil ?? paidAt;
            record = new Subscription
            {
                Id = Guid.NewGuid(), UserId = user!.Id, PlanId = plan!.Id, ProviderSubscriptionId = "page_" + paymentId,
                Status = "cancelled", CancelAtPeriodEnd = true, CurrentPeriodStart = start,
                CurrentPeriodEnd = start.AddDays(PaymentPageDays), CreatedAt = now, UpdatedAt = now,
            };
            db.Subscriptions.Add(record);
        }

        var row = stored ?? new Payment { Id = Guid.NewGuid(), ProviderPaymentId = paymentId, CreatedAt = now };
        row.SubscriptionId = record?.Id;
        row.UserId = user?.Id;
        row.ProviderSubscriptionId = record?.ProviderSubscriptionId;
        row.Email = email;
        row.AmountPaise = (int)amount.Value;
        row.Currency = WebhookJson.Text(payment, "currency") ?? "INR";
        row.Status = apply ? PaymentStatus.Captured : PaymentStatus.Review;
        row.PaidAt = paidAt;
        row.LastEventAt = eventAt ?? now;
        row.RawPayload = body;
        if (stored is null) db.Payments.Add(row);

        await AttachRefundsAsync(row, ct);

        if (apply && user!.PlanId != plan!.Id)
        {
            var plans = await db.Plans.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);
            var before = JsonSerializer.Serialize(new { user.Email, user.FullName, Plan = plans[user.PlanId], user.Role, user.IsActive }, Json);
            await planChanger.ApplyAsync(user, plan, ct);
            db.AuditLogs.Add(new AuditLog
            {
                Action = "billing.activate", EntityType = "user", EntityId = user.Id.ToString(), BeforeJson = before,
                AfterJson = JsonSerializer.Serialize(new { user.Email, user.FullName, Plan = plan.Code, user.Role, user.IsActive }, Json),
            });
        }
        return EventResult.Applied;
    }

    /// <summary>
    /// A payment that did not go through. It is stored with the reason Razorpay gave, and the plan is not touched: a plan
    /// is only given by a capture, so the user stays exactly where they were (Free, or a plan that is still running).
    /// </summary>
    private async Task<EventResult> FailedAsync(JsonElement payment, string body, DateTimeOffset? eventAt, CancellationToken ct)
    {
        var paymentId = WebhookJson.Text(payment, "id");
        if (paymentId is null) return EventResult.Ignored("No payment id");
        var stored = await db.Payments.AsNoTracking().Where(x => x.ProviderPaymentId == paymentId)
            .Select(x => x.Status).SingleOrDefaultAsync(ct);
        if (stored is not null) return EventResult.Ignored($"Payment {paymentId} is already stored as {stored}");

        var email = WebhookJson.Text(payment, "email")?.Trim().ToLowerInvariant();
        var user = string.IsNullOrEmpty(email) ? null : await db.Users.SingleOrDefaultAsync(u => u.Email == email && u.IsActive, ct);
        var now = DateTimeOffset.UtcNow;
        var at = eventAt ?? WebhookJson.Unix(payment, "created_at") ?? now;
        var code = WebhookJson.Shorten(WebhookJson.Text(payment, "error_code"), 100);
        var reason = WebhookJson.Shorten(
            WebhookJson.Text(payment, "error_description") ?? WebhookJson.Text(payment, "error_reason"), 500);

        db.Payments.Add(new Payment
        {
            Id = Guid.NewGuid(), UserId = user?.Id, ProviderPaymentId = paymentId, Email = string.IsNullOrEmpty(email) ? null : email,
            AmountPaise = (int)Math.Clamp(WebhookJson.Number(payment, "amount") ?? 0, 0, int.MaxValue),
            Currency = WebhookJson.Text(payment, "currency") ?? "INR", Status = PaymentStatus.Failed,
            FailureCode = code, FailureReason = reason, FailedAt = at, LastEventAt = at, RawPayload = body, CreatedAt = now,
        });
        db.AuditLogs.Add(new AuditLog
        {
            Action = "billing.payment-failed", EntityType = user is null ? "payment" : "user",
            EntityId = user?.Id.ToString() ?? paymentId,
            AfterJson = JsonSerializer.Serialize(new { paymentId, amountPaise = WebhookJson.Number(payment, "amount"), code, reason }, Json),
        });
        logger.LogWarning("Payment {PaymentId} failed: {Code} {Reason}", paymentId, code, reason);
        return EventResult.Applied;
    }

    /// <summary>
    /// A refund. Stored by its id and the payment's provider id, because it can arrive before the payment does; it is
    /// linked to the payment once that is known. Older events never undo newer ones.
    /// </summary>
    private async Task<EventResult> RefundAsync(string name, JsonElement refund, string body, DateTimeOffset? eventAt, CancellationToken ct)
    {
        var refundId = WebhookJson.Text(refund, "id");
        var paymentId = WebhookJson.Text(refund, "payment_id");
        if (refundId is null || paymentId is null) return EventResult.Ignored("No refund or payment id");

        var status = name switch
        {
            "refund.processed" => RefundStatus.Processed,
            "refund.failed" => RefundStatus.Failed,
            "refund.created" => RefundStatus.Created,
            _ => WebhookJson.Text(refund, "status") switch
            {
                "processed" => RefundStatus.Processed,
                "failed" => RefundStatus.Failed,
                _ => RefundStatus.Created,
            },
        };
        var now = DateTimeOffset.UtcNow;
        var at = eventAt ?? now;
        var row = await db.PaymentRefunds.SingleOrDefaultAsync(r => r.ProviderRefundId == refundId, ct);
        if (row is not null)
        {
            var older = row.EventCreatedAt is { } known && known >= at;
            if (RefundStatus.Rank(row.Status) > RefundStatus.Rank(status) || (RefundStatus.Rank(row.Status) == RefundStatus.Rank(status) && older))
                return EventResult.Ignored($"Refund {refundId} is already stored as {row.Status}");
        }
        else
        {
            row = new PaymentRefund { ProviderRefundId = refundId, CreatedAt = now };
            db.PaymentRefunds.Add(row);
        }
        row.ProviderPaymentId = WebhookJson.Shorten(paymentId, 100)!;
        row.AmountPaise = (int)Math.Clamp(WebhookJson.Number(refund, "amount") ?? 0, 0, int.MaxValue);
        row.Currency = WebhookJson.Text(refund, "currency") ?? "INR";
        row.Status = status;
        row.Speed = WebhookJson.Shorten(WebhookJson.Text(refund, "speed_processed") ?? WebhookJson.Text(refund, "speed_requested"), 20);
        row.EventCreatedAt = at;
        row.RawPayload = body;
        row.UpdatedAt = now;

        var payment = await db.Payments.SingleOrDefaultAsync(p => p.ProviderPaymentId == paymentId, ct);
        row.PaymentId = payment?.Id;
        if (payment is not null) await SetRefundedStatusAsync(payment, row, at, ct);

        db.AuditLogs.Add(new AuditLog
        {
            Action = "billing.refund", EntityType = "payment", EntityId = paymentId,
            AfterJson = JsonSerializer.Serialize(new { refundId, amountPaise = row.AmountPaise, status, known = payment is not null }, Json),
        });
        return EventResult.Applied;
    }

    /// <summary>A payment that was stored after its refunds: link them, and set the payment's status from them.</summary>
    private async Task AttachRefundsAsync(Payment payment, CancellationToken ct)
    {
        var waiting = await db.PaymentRefunds.Where(r => r.ProviderPaymentId == payment.ProviderPaymentId && r.PaymentId == null).ToListAsync(ct);
        foreach (var refund in waiting) refund.PaymentId = payment.Id;
        if (waiting.Count > 0) await SetRefundedStatusAsync(payment, null, payment.LastEventAt ?? DateTimeOffset.UtcNow, ct);
    }

    /// <summary>
    /// Sets refunded, or partially refunded, once processed refunds cover part or all of the payment. Never lowers the
    /// status. <paramref name="current"/> is the refund being applied, which is not saved yet.
    /// </summary>
    private async Task SetRefundedStatusAsync(Payment payment, PaymentRefund? current, DateTimeOffset at, CancellationToken ct)
    {
        var currentId = current?.ProviderRefundId;
        var others = await db.PaymentRefunds.AsNoTracking()
            .Where(r => r.ProviderPaymentId == payment.ProviderPaymentId && r.Status == RefundStatus.Processed && r.ProviderRefundId != currentId)
            .SumAsync(r => (long?)r.AmountPaise, ct) ?? 0;
        var refunded = others + (current is { Status: RefundStatus.Processed } ? current.AmountPaise : 0);
        var status = refunded <= 0 ? null : refunded >= payment.AmountPaise ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        if (status is null || PaymentStatus.Rank(status) <= PaymentStatus.Rank(payment.Status)) return;
        payment.Status = status;
        payment.LastEventAt = at;
    }
}
