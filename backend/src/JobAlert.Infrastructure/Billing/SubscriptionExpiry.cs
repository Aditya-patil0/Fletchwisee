using System.Text.Json;
using JobAlert.Core.Billing;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// Ends paid plans whose period is over. A webhook normally says so, but a lost one must not leave someone on a paid
/// plan for ever, so this checks the table. A subscription that should have renewed gets a short grace period for a
/// late payment; one that was cancelled ends when its paid period does.
/// </summary>
/// <remarks>
/// An unpaid subscription is ended at the provider before it ends here. Otherwise the provider keeps trying, and can
/// charge a user who is back on Free, has bought another plan, or has deleted their account. For the same reason the
/// plan of a user whom an admin disabled is not renewed. That is done here and not when the admin disables them, so a
/// provider that cannot be reached never keeps an account open, and is tried again.
/// </remarks>
public sealed class SubscriptionExpiry(
    AppDbContext db,
    PlanChanger planChanger,
    IPaymentProvider provider,
    IOptions<RazorpayOptions> options,
    ILogger<SubscriptionExpiry> logger)
{
    public static readonly TimeSpan RenewalGrace = TimeSpan.FromDays(2);

    /// <summary>After this long the plan ends here even if the provider never answers, so it is not free for ever.</summary>
    public static readonly TimeSpan ProviderPatience = TimeSpan.FromDays(7);

    private const short FreePlanId = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Returns how many subscriptions ended.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        await StopForDisabledUsersAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var due = await db.Subscriptions
            .Where(s => (s.Status == "cancelled" && s.CurrentPeriodEnd < now)
                        || ((s.Status == "active" || s.Status == "past_due") && s.CurrentPeriodEnd < now - RenewalGrace))
            .ToListAsync(ct);

        var ended = 0;
        foreach (var subscription in due)
        {
            if (subscription.Status == "cancelled" || await SettleUnpaidAsync(subscription, now, ct))
            {
                await ExpireAsync(subscription, ct);
                ended++;
            }
            // One by one, because what the provider did cannot be rolled back.
            await db.SaveChangesAsync(ct);
        }
        return ended;
    }

    /// <summary>
    /// Stops the plans of disabled users from renewing. Nothing is refunded: a user who is enabled again has the plan
    /// until the end of the period that was paid for.
    /// </summary>
    private async Task StopForDisabledUsersAsync(CancellationToken ct)
    {
        if (!options.Value.IsConfigured) return;
        var subscriptions = await (
            from s in db.Subscriptions
            join u in db.Users on s.UserId equals u.Id
            where !u.IsActive && ((s.Status == "active" && !s.CancelAtPeriodEnd) || s.Status == "past_due")
            select s).ToListAsync(ct);
        foreach (var subscription in subscriptions)
        {
            try
            {
                await StopRenewalAsync(subscription, ct);
            }
            catch (PaymentProviderException ex)
            {
                logger.LogError(ex, "Could not stop subscription {SubscriptionId} of a disabled user; trying again in an hour", subscription.ProviderSubscriptionId);
                continue;
            }
            db.AuditLogs.Add(CancelEntry(subscription, actorId: null));
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Subscription {SubscriptionId} no longer renews, because its user is disabled", subscription.ProviderSubscriptionId);
        }
    }

    /// <summary>
    /// Stops renewal at the provider and marks the row. One whose renewal failed and is being retried is ended now,
    /// because it has no paid period left to wait for. The caller saves.
    /// </summary>
    /// <exception cref="PaymentProviderException">It is not stopped, and the row is unchanged.</exception>
    public async Task StopRenewalAsync(Subscription subscription, CancellationToken ct)
    {
        if (subscription.Status == "past_due")
        {
            await EndAtProviderAsync(subscription.ProviderSubscriptionId, ct);
            subscription.Status = "cancelled";
        }
        else
        {
            await provider.CancelAtPeriodEndAsync(subscription.ProviderSubscriptionId, ct);
        }
        subscription.CancelAtPeriodEnd = true;
        subscription.UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>The activity log's entry for a plan that no longer renews.</summary>
    /// <param name="actorId">Null when nobody asked for it but this job.</param>
    public static AuditLog CancelEntry(Subscription subscription, Guid? actorId) => new()
    {
        ActorUserId = actorId, Action = "billing.cancel", EntityType = "user", EntityId = subscription.UserId.ToString(),
        AfterJson = JsonSerializer.Serialize(new { cancelAtPeriodEnd = true, subscription.CurrentPeriodEnd }, Json),
    };

    /// <summary>
    /// Ends the subscription at the provider, now. It may refuse because the subscription is already over there, while
    /// our row still says it runs (a webhook that was lost or late). Then there is nothing left to end.
    /// </summary>
    /// <exception cref="PaymentProviderException">It is not ended, and may still be charged.</exception>
    public async Task EndAtProviderAsync(string subscriptionId, CancellationToken ct)
    {
        try
        {
            await provider.CancelNowAsync(subscriptionId, ct);
        }
        catch (PaymentProviderException ex)
        {
            if (!(await provider.GetSubscriptionAsync(subscriptionId, ct)).IsOver) throw;
            logger.LogWarning(ex, "Subscription {SubscriptionId} was already over at the provider", subscriptionId);
        }
    }

    /// <summary>Marks the subscription as over, and returns its user to Free unless another paid plan runs. The caller saves.</summary>
    public async Task ExpireAsync(Subscription subscription, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        subscription.Status = "expired";
        subscription.UpdatedAt = now;

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == subscription.UserId, ct);
        if (user is null || user.PlanId != subscription.PlanId) return;
        // Another paid subscription of theirs may still run.
        var stillPaying = await db.Subscriptions.AnyAsync(
            s => s.UserId == user.Id && s.Id != subscription.Id && s.Status != "expired" && s.CurrentPeriodEnd > now, ct);
        if (stillPaying) return;

        var plans = await db.Plans.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        var free = plans[FreePlanId];
        var before = JsonSerializer.Serialize(new { user.Email, user.FullName, Plan = plans[user.PlanId].Code, user.Role, user.IsActive }, Json);
        await planChanger.ApplyAsync(user, free, ct);
        db.AuditLogs.Add(new AuditLog
        {
            Action = "billing.expire", EntityType = "user", EntityId = user.Id.ToString(),
            BeforeJson = before,
            AfterJson = JsonSerializer.Serialize(new { user.Email, user.FullName, Plan = free.Code, user.Role, user.IsActive }, Json),
        });
    }

    /// <summary>
    /// A renewal that did not arrive in time. Asks the provider first, because the payment may have worked and only its
    /// webhook was lost: then the period is moved on. Otherwise it is ended there. True if it can end here too.
    /// </summary>
    private async Task<bool> SettleUnpaidAsync(Subscription subscription, DateTimeOffset now, CancellationToken ct)
    {
        if (!options.Value.IsConfigured) return true; // no provider, so nothing can be charged
        var id = subscription.ProviderSubscriptionId;
        try
        {
            var atProvider = await provider.GetSubscriptionAsync(id, ct);
            if (atProvider.IsPaid(now))
            {
                logger.LogWarning("Subscription {SubscriptionId} was renewed, but its webhook never came; the payment is not in our list", id);
                subscription.Status = "active";
                subscription.CurrentPeriodStart = atProvider.PeriodStart ?? subscription.CurrentPeriodStart;
                subscription.CurrentPeriodEnd = atProvider.PeriodEnd!.Value;
                subscription.UpdatedAt = now;
                return false;
            }
            if (!atProvider.IsOver) await EndAtProviderAsync(id, ct);
            subscription.CancelAtPeriodEnd = true; // tells the account deletion that nothing is left to end
            return true;
        }
        catch (PaymentProviderException ex)
        {
            var giveUp = subscription.CurrentPeriodEnd < now - ProviderPatience;
            logger.LogError(ex, "Could not end unpaid subscription {SubscriptionId} at the provider; {Next}", id,
                giveUp ? "the plan ends here anyway, so check it in the Razorpay dashboard" : "trying again in an hour");
            return giveUp;
        }
    }
}
