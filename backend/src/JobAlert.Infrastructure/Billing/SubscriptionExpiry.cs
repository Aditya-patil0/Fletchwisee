using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// Ends paid plans whose period is over. A webhook normally says so, but a lost one must not leave someone on a paid
/// plan for ever, so this checks the table. A subscription that should have renewed gets a short grace period for a
/// late payment; one that was cancelled ends when its paid period does.
/// </summary>
public sealed class SubscriptionExpiry(AppDbContext db, PlanChanger planChanger)
{
    public static readonly TimeSpan RenewalGrace = TimeSpan.FromDays(2);
    private const short FreePlanId = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Returns how many subscriptions ended.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var ended = await db.Subscriptions
            .Where(s => (s.Status == "cancelled" && s.CurrentPeriodEnd < now)
                        || ((s.Status == "active" || s.Status == "past_due") && s.CurrentPeriodEnd < now - RenewalGrace))
            .ToListAsync(ct);
        if (ended.Count == 0) return 0;

        var plans = await db.Plans.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        var free = plans[FreePlanId];
        foreach (var subscription in ended)
        {
            subscription.Status = "expired";
            subscription.UpdatedAt = now;

            var user = await db.Users.SingleOrDefaultAsync(u => u.Id == subscription.UserId, ct);
            if (user is null || user.PlanId != subscription.PlanId) continue;
            // Another paid subscription of theirs may still run.
            var stillPaying = await db.Subscriptions.AnyAsync(
                s => s.UserId == user.Id && s.Id != subscription.Id && s.Status != "expired" && s.CurrentPeriodEnd > now, ct);
            if (stillPaying) continue;

            var before = JsonSerializer.Serialize(new { user.Email, user.FullName, Plan = plans[user.PlanId].Code, user.Role, user.IsActive }, Json);
            await planChanger.ApplyAsync(user, free, ct);
            db.AuditLogs.Add(new AuditLog
            {
                Action = "billing.expire", EntityType = "user", EntityId = user.Id.ToString(),
                BeforeJson = before,
                AfterJson = JsonSerializer.Serialize(new { user.Email, user.FullName, Plan = free.Code, user.Role, user.IsActive }, Json),
            });
        }
        await db.SaveChangesAsync(ct);
        return ended.Count;
    }
}
