using JobAlert.Workers.Prepare;
using Microsoft.Extensions.Options;
using JobAlert.Api.Admin;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Profile;

/// <summary>
/// An email with the user's new matching jobs, now, on a plan that allows it (Premium). It goes through the normal
/// queues: this sets the user's <see cref="NotificationSchedule.OnDemand"/> row to pending, W2 prepares the email with
/// the jobs the user has not had yet, and W3 sends it, usually within two minutes.
/// </summary>
/// <remarks>
/// One on-demand email a day (the user's day), because emails are unique by user, slot and day. When there is no new job
/// the user still gets an email that says so (<c>Prepare:SendWhenNoJobs</c>, on by default), and that uses up the day's
/// email. With the option off nothing is sent and the day is not used up, so the user can ask again later.
/// Nor does an email that failed use up the day: it is deleted, as when an admin sends a failed email again, and its jobs
/// were released already.
/// </remarks>
public sealed class OnDemandAlerts(AppDbContext db, IOptions<PrepareOptions> prepare)
{
    private const string FallbackTimezone = "Asia/Kolkata";

    public async Task<Outcome<string>> RequestAsync(Guid userId, CancellationToken ct)
    {
        var user = await (
            from u in db.Users.AsNoTracking()
            join p in db.Plans on u.PlanId equals p.Id
            where u.Id == userId
            select new { u.OnboardingCompleted, u.AlertsEnabled, u.UnsubscribedAt, u.Timezone, p.AllowsOnDemand })
            .SingleAsync(ct);
        if (!user.AllowsOnDemand)
            return Outcome<string>.Fail(StatusCodes.Status403Forbidden, "On-demand alerts are part of the Premium plan.");
        if (!user.OnboardingCompleted)
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "Please finish setting up your alerts first.");
        if (user.UnsubscribedAt is not null)
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "You unsubscribed from our emails. Switch your alerts on to get them again.");
        if (!user.AlertsEnabled)
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "Your alerts are paused. Switch them on first.");

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(user.Timezone, out var zone))
            zone = TimeZoneInfo.FindSystemTimeZoneById(FallbackTimezone);
        var now = DateTimeOffset.UtcNow;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = DateOnly.FromDateTime(local.DateTime);
        var earlier = await db.EmailDeliveries
            .SingleOrDefaultAsync(e => e.UserId == userId && e.SlotType == NotificationSchedule.OnDemand && e.LocalDate == today, ct);
        if (earlier is { Status: "ready" or "sending" })
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "Your on-demand email is already on its way.");
        if (earlier is { Status: not "failed" })
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "You already had today's on-demand email. You can ask again tomorrow.");

        var row = await db.NotificationSchedules.SingleOrDefaultAsync(s => s.UserId == userId && s.SlotType == NotificationSchedule.OnDemand, ct);
        if (row is { Status: "pending" or "processing" })
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "Your on-demand email is already on its way.");
        if (earlier is not null) db.EmailDeliveries.Remove(earlier);
        if (row is null)
        {
            row = new NotificationSchedule { UserId = userId, SlotType = NotificationSchedule.OnDemand, CreatedAt = now };
            db.NotificationSchedules.Add(row);
        }
        row.LocalTime = TimeOnly.FromDateTime(local.DateTime);
        row.IsEnabled = true;
        row.Status = "pending";
        row.NextRunAt = now;
        row.Attempts = 0;
        row.LockedAt = null;
        row.LastError = null;
        row.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.IsUniqueViolation())
        {
            return Outcome<string>.Fail(StatusCodes.Status409Conflict, "Your on-demand email is already on its way."); // two clicks at once
        }
        return Outcome<string>.Ok(prepare.Value.SendWhenNoJobs
            ? "We are looking for new jobs for you. The email arrives within a few minutes, with the new jobs or to tell you there are none."
            : "We are looking for new jobs for you. If there are any, the email arrives within a few minutes.");
    }
}
