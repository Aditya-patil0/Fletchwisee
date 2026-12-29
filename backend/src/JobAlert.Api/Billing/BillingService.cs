using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobAlert.Api.Admin;
using JobAlert.Core.Billing;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Billing;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace JobAlert.Api.Billing;

/// <summary>What the browser needs to open Razorpay's checkout.</summary>
public record SubscribeResult(string KeyId, string SubscriptionId);

public enum WebhookOutcome { Done, BadSignature, NotConfigured }

/// <summary>
/// Paid plans through Razorpay subscriptions. Starting a payment and cancelling are user actions. A plan changes only
/// when Razorpay's webhook says a payment happened: the browser's "paid" message is never trusted.
/// </summary>
public sealed class BillingService(
    AppDbContext db,
    IPaymentProvider provider,
    IOptions<RazorpayOptions> options,
    PlanChanger planChanger,
    SubscriptionExpiry expiry,
    ILogger<BillingService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] LiveStatuses = ["active", "past_due"];

    /// <summary>How often a webhook is tried when another one changes the same rows at the same moment.</summary>
    private const int WebhookAttempts = 3;

    private RazorpayOptions Settings => options.Value;

    public async Task<Outcome<SubscribeResult>> SubscribeAsync(Guid userId, string? planCode, string? period, CancellationToken ct)
    {
        if (!Settings.IsConfigured)
            return Outcome<SubscribeResult>.Fail(StatusCodes.Status503ServiceUnavailable, "Payments are not set up yet.");
        var code = planCode?.Trim().ToLowerInvariant();
        var yearly = string.Equals(period?.Trim(), "yearly", StringComparison.OrdinalIgnoreCase);
        if (period is not null && !yearly && !string.Equals(period.Trim(), "monthly", StringComparison.OrdinalIgnoreCase))
            return Outcome<SubscribeResult>.Fail(StatusCodes.Status400BadRequest, "Choose monthly or yearly.");
        var available = yearly ? Settings.AvailableYearlyPlans : Settings.AvailablePlans;
        if (code is null || !available.Contains(code))
            return Outcome<SubscribeResult>.Fail(StatusCodes.Status400BadRequest,
                yearly ? "That plan cannot be bought for a year yet." : "That plan cannot be bought yet.");

        var now = DateTimeOffset.UtcNow;
        var running = await db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && (LiveStatuses.Contains(s.Status) || (s.Status == "cancelled" && s.CurrentPeriodEnd > now)))
            .OrderByDescending(s => s.CurrentPeriodEnd).FirstOrDefaultAsync(ct);
        // Razorpay still tries to collect the renewal, so a second plan now could be charged on top of it.
        if (running is not null && running.CurrentPeriodEnd <= now)
            return Outcome<SubscribeResult>.Fail(StatusCodes.Status409Conflict,
                "The payment for your last plan is still open. Cancel that plan first, then choose another one.");
        if (running is not null)
            return Outcome<SubscribeResult>.Fail(StatusCodes.Status409Conflict,
                $"You already have a paid plan, which runs until {running.CurrentPeriodEnd:d MMM yyyy}. You can choose another one after that.");

        try
        {
            return await OpenCheckoutAsync(userId, code, yearly, ct);
        }
        catch (PaymentProviderException ex)
        {
            logger.LogError(ex, "Could not create a subscription for user {UserId}", userId);
            return Outcome<SubscribeResult>.Fail(StatusCodes.Status502BadGateway, "Could not start the payment. Please try again.");
        }
    }

    /// <summary>
    /// The subscription to pay for. One that this user started before and did not pay is used again, so the same plan
    /// opened in two tabs is paid once. Choosing another plan ends it first. If it was paid and only the webhook is still
    /// on its way, nothing new is started.
    /// </summary>
    /// <exception cref="PaymentProviderException">Nothing was started, or it is not known if the earlier one is paid.</exception>
    private async Task<Outcome<SubscribeResult>> OpenCheckoutAsync(Guid userId, string planCode, bool yearly, CancellationToken ct)
    {
        var planId = Settings.PlanIdFor(planCode, yearly)!;
        Outcome<SubscribeResult> Open(string subscriptionId) => Outcome<SubscribeResult>.Ok(new SubscribeResult(Settings.KeyId, subscriptionId));

        var checkout = await db.BillingCheckouts.SingleOrDefaultAsync(c => c.UserId == userId, ct);
        if (checkout is not null && await FindAtProviderAsync(checkout, ct) is { } atProvider)
        {
            var earlier = checkout.ProviderSubscriptionId;
            if (atProvider.IsUnpaid && checkout.ProviderPlanId == planId) return Open(earlier);
            // A paid plan that is over here, but maybe not there. One that is running here was paid just now.
            var isPast = await db.Subscriptions.AnyAsync(
                s => s.ProviderSubscriptionId == earlier && (s.Status == "expired" || s.Status == "cancelled"), ct);
            if (!atProvider.IsOver && !atProvider.IsUnpaid && !isPast)
                return Outcome<SubscribeResult>.Fail(StatusCodes.Status409Conflict,
                    "Your last payment is still being confirmed. Please check again in a few minutes, and write to us if it takes longer.");
            if (!atProvider.IsOver) await expiry.EndAtProviderAsync(earlier, ct);
        }

        var id = await provider.CreateSubscriptionAsync(planId, userId, yearly ? planCode + RazorpayOptions.YearlySuffix : planCode, ct);
        if (checkout is null) db.BillingCheckouts.Add(checkout = new BillingCheckout { UserId = userId });
        checkout.ProviderPlanId = planId;
        checkout.ProviderSubscriptionId = id;
        checkout.CreatedAt = DateTimeOffset.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
            return Open(id);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.IsUniqueViolation())
        {
            // Another tab was faster. Both get its subscription; nobody ever sees the one made here, so it is never paid.
            db.ChangeTracker.Clear();
            var winner = await db.BillingCheckouts.AsNoTracking().SingleOrDefaultAsync(c => c.UserId == userId, ct);
            return winner?.ProviderPlanId == planId
                ? Open(winner.ProviderSubscriptionId)
                : Outcome<SubscribeResult>.Fail(StatusCodes.Status409Conflict, "Another payment was started at the same moment. Please try again.");
        }
    }

    /// <summary>
    /// The earlier checkout as the provider knows it. Null if it does not know it any more: after a change from the test
    /// to the live keys, the plans have other ids and the old subscriptions do not exist there.
    /// </summary>
    private async Task<ProviderSubscription?> FindAtProviderAsync(BillingCheckout checkout, CancellationToken ct)
    {
        try
        {
            return await provider.GetSubscriptionAsync(checkout.ProviderSubscriptionId, ct);
        }
        catch (PaymentProviderException ex) when (Settings.CodeOf(checkout.ProviderPlanId) is null)
        {
            logger.LogWarning(ex, "Checkout {SubscriptionId} is for a plan that is not set up any more, so it is left", checkout.ProviderSubscriptionId);
            return null;
        }
    }

    /// <summary>
    /// Stops renewal. The plan stays until the end of the period that was paid for. While a failed renewal is retried,
    /// there may be no such period left: then the plan ends now, and the user can choose another one at once.
    /// </summary>
    public async Task<Outcome<bool>> CancelAsync(Guid userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var subscription = await db.Subscriptions
            .Where(s => s.UserId == userId && LiveStatuses.Contains(s.Status) && (!s.CancelAtPeriodEnd || s.Status == "past_due"))
            .OrderByDescending(s => s.CurrentPeriodEnd).FirstOrDefaultAsync(ct);
        if (subscription is null)
            return Outcome<bool>.Fail(StatusCodes.Status404NotFound, "You have no paid plan to cancel.");

        var unpaid = subscription.Status == "past_due";
        try
        {
            await expiry.StopRenewalAsync(subscription, ct);
        }
        catch (PaymentProviderException ex)
        {
            logger.LogError(ex, "Could not cancel subscription {SubscriptionId}", subscription.ProviderSubscriptionId);
            return Outcome<bool>.Fail(StatusCodes.Status502BadGateway, "Could not cancel just now. Please try again.");
        }

        db.AuditLogs.Add(SubscriptionExpiry.CancelEntry(subscription, actorId: userId));
        if (unpaid && subscription.CurrentPeriodEnd <= now) await expiry.ExpireAsync(subscription, ct);
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    /// <summary>
    /// Before an account is deleted: ends every subscription of the user that Razorpay could still charge, now, so a
    /// deleted user is never charged again. Each one ended is saved at once, so a retry after a failure skips it.
    /// Returns a message for the user if one could not be ended; the account must then not be deleted.
    /// </summary>
    public async Task<string?> EndSubscriptionsForDeletionAsync(Guid userId, CancellationToken ct)
    {
        // Every one Razorpay may still charge, also a renewal being retried after its period ended, and one that expired
        // here without being ended there.
        var subscriptions = await db.Subscriptions
            .Where(s => s.UserId == userId && (LiveStatuses.Contains(s.Status) || (s.Status == "expired" && !s.CancelAtPeriodEnd)))
            .ToListAsync(ct);
        foreach (var subscription in subscriptions)
        {
            try
            {
                await expiry.EndAtProviderAsync(subscription.ProviderSubscriptionId, ct);
            }
            catch (PaymentProviderException ex)
            {
                logger.LogError(ex, "Could not end subscription {SubscriptionId} before deleting its user", subscription.ProviderSubscriptionId);
                return "We could not cancel your paid plan just now, so your account is not deleted yet. Please try again in a few minutes.";
            }
            subscription.Status = "cancelled";
            subscription.CancelAtPeriodEnd = true;
            subscription.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Ended subscription {SubscriptionId} because its user deletes their account", subscription.ProviderSubscriptionId);
        }
        return null;
    }

    /// <summary>The signature Razorpay puts in X-Razorpay-Signature: HMAC SHA256 of the body, in hex.</summary>
    public static string Sign(string body, string secret) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

    public async Task<WebhookOutcome> HandleWebhookAsync(string body, string? signature, string? eventId, CancellationToken ct)
    {
        if (!Settings.IsConfigured) return WebhookOutcome.NotConfigured;
        var expected = Encoding.ASCII.GetBytes(Sign(body, Settings.WebhookSecret));
        var given = Encoding.ASCII.GetBytes((signature ?? "").Trim().ToLowerInvariant());
        if (!CryptographicOperations.FixedTimeEquals(expected, given)) return WebhookOutcome.BadSignature;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return WebhookOutcome.Done; // signed but not something we know
        }

        using (document)
        {
            for (var attempt = 1; ; attempt++)
            {
                if (await TryApplyAsync(document.RootElement, body, eventId, lastAttempt: attempt == WebhookAttempts, ct)) break;
            }
        }
        return WebhookOutcome.Done;
    }

    /// <summary>
    /// Applies an event and saves everything it changed together. False: another event got in the way, so nothing was
    /// saved and this one must be applied again. On the last attempt the error is thrown instead, so Razorpay gets a
    /// 500 and delivers the event again later.
    /// </summary>
    private async Task<bool> TryApplyAsync(JsonElement root, string body, string? eventId, bool lastAttempt, CancellationToken ct)
    {
        try
        {
            // The event id is remembered only when the event changed something. One that was ignored, for example
            // for a plan that is not set up yet, can then be delivered again and handled once that is fixed.
            var changed = await ApplyEventAsync(root, body, ct);
            if (changed)
            {
                if (!string.IsNullOrWhiteSpace(eventId))
                    db.WebhookEvents.Add(new WebhookEvent { Id = eventId.Trim(), ReceivedAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync(ct);
            }
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            var id = eventId?.Trim();
            if (!string.IsNullOrEmpty(id) && await db.WebhookEvents.AnyAsync(e => e.Id == id, ct))
            {
                logger.LogInformation("Razorpay event {EventId} was already handled", eventId);
                return true;
            }
            // Another event stored the same subscription or payment first: "activated" and "charged" of a new plan come
            // at the same moment. Applied again, this one finds those rows and adds what is still missing.
            if (lastAttempt) throw;
            return false;
        }
    }

    private async Task<bool> ApplyEventAsync(JsonElement root, string body, CancellationToken ct)
    {
        var name = Text(root, "event");
        var subscription = Find(root, "payload", "subscription", "entity");
        var payment = Find(root, "payload", "payment", "entity");
        // A payment on a hosted payment page or link: no subscription behind it, so it is one paid month.
        if (subscription is null) return name == "payment.captured" && payment is { } page && await PaymentPageAsync(page, body, ct);
        var subscriptionId = Text(subscription.Value, "id");
        if (subscriptionId is null) return false;

        switch (name)
        {
            case "subscription.activated" or "subscription.charged":
                return await PaidAsync(subscription.Value, subscriptionId, payment, body, ct);
            case "subscription.halted" or "subscription.pending":
                return await SetStatusAsync(subscriptionId, "past_due", subscription.Value, ct);
            case "subscription.cancelled" or "subscription.completed":
                return await SetStatusAsync(subscriptionId, "cancelled", subscription.Value, ct);
            default:
                return false;
        }
    }

    private async Task<bool> PaidAsync(JsonElement subscription, string subscriptionId, JsonElement? payment, string body, CancellationToken ct)
    {
        var notes = Find(subscription, "notes");
        var providerPlanId = Text(subscription, "plan_id");
        var noteCode = notes is { } n ? Text(n, "plan_code") : null;
        var planCode = Settings.CodeOf(providerPlanId) ?? RazorpayOptions.BaseCode(noteCode);
        var yearly = Settings.CodeOf(providerPlanId) is not null
            ? Settings.IsYearly(providerPlanId)
            : noteCode?.EndsWith(RazorpayOptions.YearlySuffix, StringComparison.OrdinalIgnoreCase) == true;
        var plan = planCode is null ? null : await db.Plans.AsNoTracking().SingleOrDefaultAsync(p => p.Code == planCode && p.IsActive, ct);
        if (plan is null)
        {
            logger.LogWarning("Razorpay subscription {SubscriptionId} is for a plan we do not know", subscriptionId);
            return false;
        }

        var email = payment is { } p0 ? Text(p0, "email")?.Trim().ToLowerInvariant() : null;
        var user = await FindUserAsync(notes, email, ct);
        var amount = payment is { } p1 ? Number(p1, "amount") : null;
        // The amount must be the plan's price for the period, or the payment is left for an admin to look at.
        var price = plan.PriceInr * 100L * (yearly ? RazorpayOptions.YearlyPriceMonths : 1);
        var mismatch = amount is not null && amount != price;
        if (mismatch) logger.LogWarning("Payment for subscription {SubscriptionId} is {Amount} paise, not the plan's price", subscriptionId, amount);
        var apply = user is not null && !mismatch;

        var now = DateTimeOffset.UtcNow;
        Subscription? record = null;
        if (apply)
        {
            record = await db.Subscriptions.SingleOrDefaultAsync(s => s.ProviderSubscriptionId == subscriptionId, ct);
            var start = Unix(subscription, "current_start") ?? now;
            var end = Unix(subscription, "current_end") ?? (yearly ? start.AddYears(1).AddDays(1) : start.AddDays(31));
            if (record is null)
            {
                record = new Subscription
                {
                    Id = Guid.NewGuid(), UserId = user!.Id, PlanId = plan.Id, ProviderSubscriptionId = subscriptionId,
                    Status = "active", CurrentPeriodStart = start, CurrentPeriodEnd = end, CreatedAt = now, UpdatedAt = now,
                };
                db.Subscriptions.Add(record);
            }
            else
            {
                record.Status = "active";
                record.PlanId = plan.Id;
                if (end > record.CurrentPeriodEnd) record.CurrentPeriodEnd = end;
                if (start > record.CurrentPeriodStart) record.CurrentPeriodStart = start;
                record.UpdatedAt = now;
            }
        }

        if (payment is { } pay && Text(pay, "id") is { } paymentId
            && !await db.Payments.AnyAsync(x => x.ProviderPaymentId == paymentId, ct))
        {
            db.Payments.Add(new Payment
            {
                Id = Guid.NewGuid(), SubscriptionId = record?.Id, UserId = user?.Id, ProviderPaymentId = paymentId,
                ProviderSubscriptionId = subscriptionId, Email = email, AmountPaise = (int)(amount ?? 0),
                Currency = Text(pay, "currency") ?? "INR", Status = apply ? "captured" : "review",
                PaidAt = Unix(pay, "created_at") ?? now, RawPayload = body, CreatedAt = now,
            });
        }

        if (apply && user!.PlanId != plan.Id)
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
        return true;
    }

    /// <summary>How long a plan paid on a hosted payment page lasts. There is no renewal: the user pays again.</summary>
    public const int PaymentPageDays = 30;

    /// <summary>
    /// A one-time payment from a Razorpay payment page or link (<c>payment.captured</c> with no subscription). The plan
    /// is the one whose price equals the amount, the user is the one with the payer's email. It is stored as a cancelled
    /// subscription of <see cref="PaymentPageDays"/> days, so the hourly job ends it by itself and nothing is ever
    /// asked of Razorpay for it. A payment that fits no plan or no user is kept for an admin (status review).
    /// </summary>
    private async Task<bool> PaymentPageAsync(JsonElement payment, string body, CancellationToken ct)
    {
        var paymentId = Text(payment, "id");
        if (paymentId is null || await db.Payments.AnyAsync(x => x.ProviderPaymentId == paymentId, ct)) return false;
        var amount = Number(payment, "amount");
        if (amount is null or <= 0) return false;

        var email = Text(payment, "email")?.Trim().ToLowerInvariant();
        var user = email is null ? null : await db.Users.SingleOrDefaultAsync(u => u.Email == email && u.IsActive, ct);
        var plan = await db.Plans.AsNoTracking()
            .Where(p => p.IsActive && p.PriceInr > 0 && p.PriceInr * 100L == amount)
            .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        var apply = user is not null && plan is not null;
        if (!apply) logger.LogWarning("Payment {PaymentId} from a payment page was not applied: {Why}", paymentId, user is null ? "no user with the payer's email" : "no plan costs this amount");

        var now = DateTimeOffset.UtcNow;
        var paidAt = Unix(payment, "created_at") ?? now;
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

        db.Payments.Add(new Payment
        {
            Id = Guid.NewGuid(), SubscriptionId = record?.Id, UserId = user?.Id, ProviderPaymentId = paymentId,
            ProviderSubscriptionId = record?.ProviderSubscriptionId, Email = email, AmountPaise = (int)amount.Value,
            Currency = Text(payment, "currency") ?? "INR", Status = apply ? "captured" : "review",
            PaidAt = paidAt, RawPayload = body, CreatedAt = now,
        });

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
        return true;
    }

    private async Task<bool> SetStatusAsync(string subscriptionId, string status, JsonElement fromProvider, CancellationToken ct)
    {
        var record = await db.Subscriptions.SingleOrDefaultAsync(s => s.ProviderSubscriptionId == subscriptionId, ct);
        if (record is null || record.Status == "expired") return false;
        record.Status = status;
        if (status == "cancelled") record.CancelAtPeriodEnd = true;
        if (Unix(fromProvider, "current_end") is { } end && end > record.CurrentPeriodEnd) record.CurrentPeriodEnd = end;
        record.UpdatedAt = DateTimeOffset.UtcNow;
        return true;
    }

    /// <summary>The user named in the subscription's notes. Without one (a link made in the Razorpay dashboard), the payer's email.</summary>
    private async Task<User?> FindUserAsync(JsonElement? notes, string? email, CancellationToken ct)
    {
        if (notes is { } n && Text(n, "user_id") is { } text && Guid.TryParse(text, out var id))
            return await db.Users.SingleOrDefaultAsync(u => u.Id == id && u.IsActive, ct);
        return email is null ? null : await db.Users.SingleOrDefaultAsync(u => u.Email == email && u.IsActive, ct);
    }

    private static JsonElement? Find(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        }
        return element.ValueKind == JsonValueKind.Object ? element : null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static long? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number : null;

    private static DateTimeOffset? Unix(JsonElement element, string name) =>
        Number(element, name) is { } seconds and > 0 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
}
