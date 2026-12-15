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
/// charge a user who is back on Free, has bought another plan, or has deleted their account.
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
