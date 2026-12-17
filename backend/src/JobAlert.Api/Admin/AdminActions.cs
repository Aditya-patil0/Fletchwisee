using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Fetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Admin;

/// <summary>What happened, in words the admin page shows as it is.</summary>
public record ActionDone(string Message);

/// <summary>
/// The admin's repair actions: run a fetch slot again, and send a failed email again. Both are audited. Neither does the
/// work in the request: the fetch runs in the background (<see cref="ManualFetch"/>), and the email is prepared by the
/// prepare worker within a minute, through its normal queue.
/// </summary>
public sealed class AdminActions(
    AppDbContext db, AdminAudit audit, IOptions<FetchOptions> fetchOptions, IServiceProvider services)
{
    private const string FallbackTimezone = "Asia/Kolkata";

    /// <summary>
    /// Runs a slot's fetch now. Allowed once the slot's time has passed today, while it has no successful run today and
    /// nothing is fetching. Unlike the timer, it is allowed after the slot's last retry or late in the day; the slot's
    /// emails then go out as soon as they are prepared.
    /// </summary>
    public async Task<Outcome<ActionDone>> RunFetchAsync(Guid actorId, string? slot, CancellationToken ct)
    {
        if (slot is null || !SlotScheduler.SlotTypes.Contains(slot))
            return Outcome<ActionDone>.Fail(400, "The slot must be morning, afternoon or evening.");
        // Only where the workers run: an API-only server must not fetch.
        if (services.GetService<ManualFetch>() is not { } manual)
            return Outcome<ActionDone>.Fail(409, "The workers are switched off on this server (Workers:Enabled), so it cannot fetch.");

        var options = fetchOptions.Value;
        var zone = FindZone(options.TimeZone);
        var now = DateTimeOffset.UtcNow;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var slotTime = SlotScheduler.ParseSlotTimes(options)[Array.IndexOf(SlotScheduler.SlotTypes, slot)];
        if (TimeOnly.FromDateTime(local.DateTime) < slotTime)
            return Outcome<ActionDone>.Fail(409, $"The {slot} fetch is due at {slotTime:HH:mm}. Wait for it.");

        var dayStart = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local.Date, zone), TimeSpan.Zero);
        var orphanBefore = now.AddMinutes(-options.OrphanRunAfterMinutes);
        var todays = await db.FetchRuns.AsNoTracking()
            .Where(r => r.StartedAt >= dayStart && (r.SlotType == slot || r.Status == "running"))
            .Select(r => new { r.SlotType, r.Status, r.StartedAt })
            .ToListAsync(ct);
        if (todays.Any(r => r.SlotType == slot && r.Status is "success" or "partial"))
            return Outcome<ActionDone>.Fail(409, $"The {slot} fetch already worked today.");
        if (todays.Any(r => r.Status == "running" && r.StartedAt > orphanBefore))
            return Outcome<ActionDone>.Fail(409, "A fetch is running now. Try again when it has finished.");

        audit.Record(actorId, "fetch.run", "fetch", slot, null, new { name = $"{slot} fetch", slot });
        await db.SaveChangesAsync(ct);
        manual.Start(slot);
        return Outcome<ActionDone>.Ok(new($"The {slot} fetch has started. It shows under Fetch runs when it finishes."));
    }

    /// <summary>
    /// Prepares a fresh email for the slot of a failed one. The failed email's jobs were released when it failed, so it
    /// cannot be sent as it was; the prepare worker builds a new one with those jobs and any newer ones. A user gets one
    /// email per slot and day, so a failed email of today is deleted first, and an older one is refused while today's
    /// email of its slot is still to come: the new one would take its place.
    /// </summary>
    public async Task<Outcome<ActionDone>> ResendEmailAsync(Guid actorId, long emailId, CancellationToken ct)
    {
        var email = await db.EmailDeliveries.FirstOrDefaultAsync(e => e.Id == emailId, ct);
        if (email is null) return Outcome<ActionDone>.Fail(404, "This email does not exist any more.");
        if (email.Status != "failed") return Outcome<ActionDone>.Fail(409, "Only a failed email can be sent again.");

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == email.UserId)
            .Select(u => new { u.FullName, u.Email, u.IsActive, u.AlertsEnabled, u.UnsubscribedAt, u.Timezone })
            .SingleAsync(ct);
        var name = string.IsNullOrWhiteSpace(user.FullName) ? user.Email : user.FullName;
        if (!user.IsActive) return Outcome<ActionDone>.Fail(409, $"{name} is disabled, so gets no emails.");
        if (user.UnsubscribedAt is not null) return Outcome<ActionDone>.Fail(409, $"{name} unsubscribed, so gets no emails.");
        if (!user.AlertsEnabled) return Outcome<ActionDone>.Fail(409, $"{name} paused their alerts.");

        var schedule = await db.NotificationSchedules
            .FirstOrDefaultAsync(s => s.UserId == email.UserId && s.SlotType == email.SlotType, ct);
        if (schedule is not { IsEnabled: true })
            return Outcome<ActionDone>.Fail(409, $"The {email.SlotType} alert is switched off for {name}'s plan.");
        if (schedule.Status == "processing")
            return Outcome<ActionDone>.Fail(409, $"{name}'s {email.SlotType} email is being prepared now. Try again in a minute.");

        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, FindZone(user.Timezone)).DateTime;
        var today = DateOnly.FromDateTime(local);
        var hasToday = await db.EmailDeliveries.AnyAsync(e =>
            e.UserId == email.UserId && e.SlotType == email.SlotType && e.LocalDate == today && e.Id != email.Id, ct);
        if (hasToday)
            return Outcome<ActionDone>.Fail(409, $"{name} already has today's {email.SlotType} email. The jobs go out in the next one.");

        if (email.LocalDate != today)
        {
            if (email.SlotType == NotificationSchedule.OnDemand)
                return Outcome<ActionDone>.Fail(409, $"This would use up {name}'s on-demand email of today. They can ask for a new one themselves.");
            if (TimeOnly.FromDateTime(local) < schedule.LocalTime)
                return Outcome<ActionDone>.Fail(409,
                    $"{name}'s {email.SlotType} email of today goes out at {schedule.LocalTime:HH:mm}, and takes these jobs along if they are still new. Sending one now would replace it.");
        }

        var before = new { name, emailId, slot = email.SlotType, localDate = email.LocalDate, error = email.Error };
        if (email.LocalDate == today) db.EmailDeliveries.Remove(email);
        schedule.Status = "pending";
        schedule.NextRunAt = DateTimeOffset.UtcNow;
        schedule.Attempts = 0;
        schedule.LockedAt = null;
        schedule.LastError = null;
        schedule.UpdatedAt = DateTimeOffset.UtcNow;
        audit.Record(actorId, "email.resend", "user", email.UserId, before, new { name, slot = email.SlotType });
        await db.SaveChangesAsync(ct);
        return Outcome<ActionDone>.Ok(new($"{name}'s {email.SlotType} email will be prepared and sent within a few minutes."));
    }

    private static TimeZoneInfo FindZone(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.FindSystemTimeZoneById(FallbackTimezone);
}
