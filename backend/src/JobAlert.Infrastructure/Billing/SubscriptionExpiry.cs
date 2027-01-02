using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// Ends paid plans whose period is over. A plan paid on a payment page or link is stored as a cancelled subscription
/// that runs for a fixed number of days and never renews, so this is the only thing that returns the user to Free.
/// </summary>
public sealed class SubscriptionExpiry(AppDbContext db, PlanChanger planChanger, ILogger<SubscriptionExpiry> logger)
{
    private const short FreePlanId = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Returns how many subscriptions ended.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var due = await db.Subscriptions
            .Where(s => s.Status != "expired" && s.CurrentPeriodEnd < now)
            .ToListAsync(ct);

        foreach (var subscription in due)
        {
            await ExpireAsync(subscription, ct);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Subscription {SubscriptionId} ended", subscription.ProviderSubscriptionId);
        }
        return due.Count;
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
}
