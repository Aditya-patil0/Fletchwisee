using System.Globalization;
using JobAlert.Api.Otp;
using JobAlert.Api.Profile;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>A spreadsheet to download, and its file name.</summary>
public record ExportFile(string FileName, byte[] Content);

/// <summary>
/// Every user as one spreadsheet, with the columns the admin chose, for feedback calls and to see why people leave.
/// Needs an emailed code (<see cref="OtpPurposes.UsersExport"/>) because it holds mobile numbers. Each download is in
/// the audit log with the columns and the number of rows; the data itself is never logged.
/// </summary>
public sealed class UserExport(AppDbContext db, PhoneProtector phones, OtpService otp, AdminAudit audit)
{
    /// <summary>The groups of columns an admin can choose. Name and email are always in.</summary>
    public static readonly string[] Groups = ["mobile", "plan", "dates", "preferences", "alerts", "unsubscribe", "feedback"];

    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    public async Task<Outcome<ExportFile>> ExportAsync(Guid actorId, string? columns, CancellationToken ct)
    {
        if (await otp.RequireAsync<ExportFile>(actorId, OtpPurposes.UsersExport, ct) is { } locked) return locked;
        var chosen = (columns ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.ToLowerInvariant()).ToHashSet();
        if (chosen.Except(Groups).FirstOrDefault() is { } unknown)
            return Outcome<ExportFile>.Fail(StatusCodes.Status400BadRequest, $"Unknown column: {unknown}.");
        bool Has(string group) => chosen.Contains(group);

        var users = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).Select(u => new
        {
            u.Id, u.FullName, u.Email, u.PhoneEncrypted, u.PhoneCountry, u.PhoneOnWhatsApp, u.City,
            Plan = db.Plans.Where(p => p.Id == u.PlanId).Select(p => p.Name).FirstOrDefault(),
            Subscription = db.Subscriptions.Where(s => s.UserId == u.Id).OrderByDescending(s => s.CurrentPeriodEnd)
                .Select(s => new { s.Status, s.CurrentPeriodEnd }).FirstOrDefault(),
            PaidPaise = db.Payments.Where(p => p.UserId == u.Id && p.Status == "captured").Sum(p => (long?)p.AmountPaise) ?? 0,
            Payments = db.Payments.Count(p => p.UserId == u.Id && p.Status == "captured"),
            u.CreatedAt, u.LastLoginAt, u.IsActive,
            Roles = (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                     where ur.UserId == u.Id orderby ur.IsPrimary descending select r.Name).ToList(),
            Preferences = db.UserPreferences.Where(p => p.UserId == u.Id).Select(p => new { p.WorkModes, p.PreferredLocations }).FirstOrDefault(),
            u.AlertsEnabled,
            Slots = db.NotificationSchedules.Where(s => s.UserId == u.Id && s.IsEnabled && s.SlotType != NotificationSchedule.OnDemand)
                .OrderBy(s => s.LocalTime).Select(s => s.SlotType).ToList(),
            u.UnsubscribedAt, u.UnsubscribeReason, u.UnsubscribeNote,
        }).ToListAsync(ct);

        var header = new List<string> { "Name", "Email" };
        if (Has("mobile")) header.AddRange(["Mobile", "On WhatsApp"]);
        if (Has("plan")) header.AddRange(["Plan", "Subscription", "Paid till", "Payments", "Total paid (INR)"]);
        if (Has("dates")) header.AddRange(["Joined", "Last sign-in", "Account"]);
        if (Has("preferences")) header.AddRange(["Roles", "City", "Preferred cities", "Work mode"]);
        if (Has("alerts")) header.AddRange(["Alerts", "Alert times"]);
        if (Has("unsubscribe")) header.AddRange(["Unsubscribed on", "Why"]);
        if (Has("feedback")) header.Add("Feedback");

        var rows = users.Select(u =>
        {
            var row = new List<string> { u.FullName ?? "", u.Email };
            if (Has("mobile"))
            {
                var phone = phones.Read(u.PhoneEncrypted, u.Id);
                row.AddRange([string.IsNullOrEmpty(phone) ? "" : $"{u.PhoneCountry ?? ""} {phone}".Trim(), u.PhoneOnWhatsApp ? "Yes" : "No"]);
            }
            if (Has("plan"))
                row.AddRange([u.Plan ?? "", u.Subscription?.Status ?? "", Day(u.Subscription?.CurrentPeriodEnd),
                    u.Payments.ToString(CultureInfo.InvariantCulture), (u.PaidPaise / 100m).ToString("0.00", CultureInfo.InvariantCulture)]);
            if (Has("dates")) row.AddRange([Day(u.CreatedAt), Day(u.LastLoginAt), u.IsActive ? "Active" : "Disabled"]);
            if (Has("preferences"))
                row.AddRange([string.Join(", ", u.Roles), u.City ?? "", string.Join(", ", u.Preferences?.PreferredLocations ?? []),
                    string.Join(", ", u.Preferences?.WorkModes ?? [])]);
            if (Has("alerts"))
                row.AddRange([u.UnsubscribedAt is not null ? "Unsubscribed" : u.AlertsEnabled ? "On" : "Paused", string.Join(", ", u.Slots)]);
            if (Has("unsubscribe")) row.AddRange([Day(u.UnsubscribedAt), LeaveReasons.Label(u.UnsubscribeReason)]);
            if (Has("feedback")) row.Add(u.UnsubscribeNote ?? "");
            return (IReadOnlyList<string>)row;
        }).ToList();

        var content = XlsxWriter.Write("Users", header, rows);
        audit.Record(actorId, "users.export", "user", "all", null, new { Columns = chosen.Order().ToArray(), Rows = rows.Count });
        await db.SaveChangesAsync(ct);
        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Outcome<ExportFile>.Ok(new ExportFile($"fletchwisee-users-{today}.xlsx", content));
    }

    private static string Day(DateTimeOffset? at) =>
        at is { } value ? TimeZoneInfo.ConvertTime(value, India).ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "";
}
