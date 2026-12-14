using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// The one place that moves a user to another plan: the admin screen, a payment and the end of a paid period all use
/// it. It changes the tracked rows only; the caller saves.
/// </summary>
public sealed class PlanChanger(AppDbContext db)
{
    private static readonly string[] SlotOrder = ["morning", "afternoon", "evening"];

    /// <summary>Gives the user the plan, and switches off alert times a smaller plan does not allow.</summary>
    public async Task ApplyAsync(User user, Plan plan, CancellationToken ct)
    {
        user.PlanId = plan.Id;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await LimitSlotsAsync(user.Id, plan.MaxSlotsPerDay, ct);
    }

    /// <summary>
    /// Keeps at most <paramref name="max"/> alert times switched on, the earliest of the day first, as a smaller plan
    /// allows. A switched-off slot that was waiting to be prepared goes back to idle. A bigger plan switches nothing
    /// on: the user chooses their extra times.
    /// </summary>
    private async Task LimitSlotsAsync(Guid userId, int max, CancellationToken ct)
    {
        var enabled = (await db.NotificationSchedules.Where(s => s.UserId == userId && s.IsEnabled && s.SlotType != NotificationSchedule.OnDemand).ToListAsync(ct))
            .OrderBy(s => Array.IndexOf(SlotOrder, s.SlotType)).ToList();
        foreach (var slot in enabled.Skip(max))
        {
            slot.IsEnabled = false;
            if (slot.Status == "pending")
            {
                slot.Status = "idle";
                slot.NextRunAt = null;
            }
            slot.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }
}
