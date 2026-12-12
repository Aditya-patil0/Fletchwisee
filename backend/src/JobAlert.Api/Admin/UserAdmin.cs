using JobAlert.Api.Auth;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Admin;

/// <summary>
/// A user in the admin list. Status is the one that matters most: disabled, unsubscribed, onboarding or active; only
/// active users get emails. FailedEmails counts failed, bounced and complained emails of the last 7 days.
/// </summary>
public record AdminUserRow(
    Guid Id, string? FullName, string Email, string? Username, string Plan, bool IsAdmin, string Status,
    bool AlertsEnabled, bool UsesGoogle, bool HasPassword, string? PrimaryRole, int FailedEmails,
    DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);

public record AdminSlot(string Slot, TimeOnly LocalTime, bool IsEnabled, string Status);

public record AdminEmail(
    long Id, string Slot, DateOnly LocalDate, string Status, int JobCount, int TotalMatches,
    DateTimeOffset QueuedAt, DateTimeOffset? SentAt, string? Error);

/// <summary>
/// Everything an admin may see of one user. The phone number is left out on purpose: it is stored encrypted, and
/// nothing an admin does needs it.
/// </summary>
public record AdminUserDetails(
    AdminUserRow User, string? City, string Timezone, string[] Roles, string[] CompanyTypes, string[] WorkModes,
    string[] Locations, string[] Skills, string? Experience, List<AdminSlot> Slots, List<AdminEmail> RecentEmails,
    int SavedJobs);

/// <param name="Status">active, onboarding, unsubscribed or disabled.</param>
/// <param name="FailedEmail">True: only users with a failed email in the last 7 days.</param>
public record UserFilter(string? Search, string? Plan, string? Status, bool? FailedEmail, bool? Admin, int? Page, int? PageSize);

/// <summary>The changes an admin can make. Left out means unchanged.</summary>
/// <param name="Plan">free, pro or premium. Billing does not exist yet, so this is how a plan is given.</param>
public record UserChange(string? Plan, bool? IsAdmin, bool? IsActive);

/// <summary>The users list, one user's details, and the plan, admin and disabled switches. Every change is audited.</summary>
public sealed class UserAdmin(AppDbContext db, AdminAudit audit, IOptions<AdminOptions> admins)
{
    private const int RecentEmailCount = 10;
    private static readonly string[] FailedStatuses = ["failed", "bounced", "complained"];
    private static readonly string[] SlotOrder = ["morning", "afternoon", "evening"];

    /// <summary>Two queries per page, however many users there are.</summary>
    public async Task<Page<AdminUserRow>> ListAsync(UserFilter filter, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var like = Paging.Like(filter.Search);
            query = query.Where(u =>
                EF.Functions.ILike(u.Email, like, Paging.EscapeChar)
                || (u.FullName != null && EF.Functions.ILike(u.FullName, like, Paging.EscapeChar))
                || (u.Username != null && EF.Functions.ILike(u.Username, like, Paging.EscapeChar)));
        }
        if (!string.IsNullOrWhiteSpace(filter.Plan))
            query = query.Where(u => db.Plans.Any(p => p.Id == u.PlanId && p.Code == filter.Plan));
        query = filter.Status switch
        {
            "disabled" => query.Where(u => !u.IsActive),
            "unsubscribed" => query.Where(u => u.IsActive && u.UnsubscribedAt != null),
            "onboarding" => query.Where(u => u.IsActive && u.UnsubscribedAt == null && !u.OnboardingCompleted),
            "active" => query.Where(u => u.IsActive && u.UnsubscribedAt == null && u.OnboardingCompleted),
            _ => query,
        };
        var since = DateTimeOffset.UtcNow.AddDays(-7);
        if (filter.FailedEmail == true)
            query = query.Where(u => db.EmailDeliveries.Any(e => e.UserId == u.Id && FailedStatuses.Contains(e.Status) && e.QueuedAt >= since));
        if (filter.Admin is { } isAdmin) query = query.Where(u => (u.Role == "admin") == isAdmin);

        var total = await query.CountAsync(ct);
        var (skip, take) = Paging.Range(filter.Page, filter.PageSize);
        var rows = await Rows(query.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id).Skip(skip).Take(take), since)
            .ToListAsync(ct);
        return new Page<AdminUserRow>(rows, total);
    }

    public async Task<AdminUserDetails?> GetAsync(Guid id, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-7);
        var row = await Rows(db.Users.AsNoTracking().Where(u => u.Id == id), since).SingleOrDefaultAsync(ct);
        if (row is null) return null;

        var user = await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => new { u.City, u.Timezone }).SingleAsync(ct);
        var preferences = await db.UserPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == id, ct);
        var roles = await (
            from ur in db.UserRoles.AsNoTracking()
            join r in db.Roles on ur.RoleId equals r.Id
            where ur.UserId == id
            orderby ur.IsPrimary descending, r.SortOrder
            select r.Name).ToArrayAsync(ct);
        var types = await (
            from ut in db.UserCompanyTypes.AsNoTracking()
            join t in db.CompanyTypes on ut.CompanyTypeId equals t.Id
            where ut.UserId == id
            orderby t.Id
            select t.Name).ToArrayAsync(ct);
        var slots = (await db.NotificationSchedules.AsNoTracking().Where(s => s.UserId == id)
                .Select(s => new AdminSlot(s.SlotType, s.LocalTime, s.IsEnabled, s.Status)).ToListAsync(ct))
            .OrderBy(s => Array.IndexOf(SlotOrder, s.Slot)).ToList();
        var emails = await db.EmailDeliveries.AsNoTracking().Where(e => e.UserId == id)
            .OrderByDescending(e => e.QueuedAt).ThenByDescending(e => e.Id).Take(RecentEmailCount)
            .Select(e => new AdminEmail(e.Id, e.SlotType, e.LocalDate, e.Status, e.JobCount, e.TotalMatches, e.QueuedAt, e.SentAt, e.Error))
            .ToListAsync(ct);
        var saved = await db.UserJobs.CountAsync(j => j.UserId == id && j.IsSaved, ct);

        return new AdminUserDetails(
            row, user.City, user.Timezone, roles, types,
            preferences?.WorkModes ?? [], preferences?.PreferredLocations ?? [], preferences?.Skills ?? [],
            preferences?.Experience, slots, emails, saved);
    }

    public async Task<Outcome<AdminUserDetails>> UpdateAsync(Guid actorId, Guid id, UserChange change, CancellationToken ct)
    {
        if (change is { Plan: null, IsAdmin: null, IsActive: null })
            return Fail(StatusCodes.Status400BadRequest, "Nothing to change.");
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return Fail(StatusCodes.Status404NotFound, "That user does not exist.");

        // An admin who locks themselves out may leave nobody who can let them back in.
        if (id == actorId && (change.IsAdmin == false || change.IsActive == false))
            return Fail(StatusCodes.Status400BadRequest, "You cannot remove your own admin access or disable yourself. Ask another admin.");
        if (change.IsAdmin == false && user.Role == "admin" && admins.Value.Includes(user.Email))
            return Fail(StatusCodes.Status409Conflict,
                $"{user.Email} is in Admin__Emails, so the next sign-in would make them an admin again. Remove the address there first.");

        Plan? plan = null;
        if (change.Plan is { } code)
        {
            plan = await db.Plans.SingleOrDefaultAsync(p => p.Code == code && p.IsActive, ct);
            if (plan is null) return Fail(StatusCodes.Status400BadRequest, "Choose free, pro or premium.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (plan is not null && plan.Id != user.PlanId)
        {
            var before = Snapshot(user, await PlanCodeAsync(user.PlanId, ct));
            user.PlanId = plan.Id;
            await LimitSlotsAsync(user.Id, plan.MaxSlotsPerDay, ct);
            audit.Record(actorId, "user.plan", "user", id, before, Snapshot(user, plan.Code));
        }
        if (change.IsAdmin is { } isAdmin && isAdmin != (user.Role == "admin"))
        {
            var before = Snapshot(user, await PlanCodeAsync(user.PlanId, ct));
            user.Role = isAdmin ? "admin" : "user";
            audit.Record(actorId, isAdmin ? "user.admin-grant" : "user.admin-revoke", "user", id, before,
                Snapshot(user, await PlanCodeAsync(user.PlanId, ct)));
        }
        if (change.IsActive is { } isActive && isActive != user.IsActive)
        {
            var before = Snapshot(user, await PlanCodeAsync(user.PlanId, ct));
            // A disabled user is signed out at their next request, see AuthSetup, and gets no more emails.
            user.IsActive = isActive;
            audit.Record(actorId, isActive ? "user.enable" : "user.disable", "user", id, before,
                Snapshot(user, await PlanCodeAsync(user.PlanId, ct)));
        }
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Outcome<AdminUserDetails>.Ok((await GetAsync(id, ct))!);
    }

    /// <summary>
    /// Keeps at most <paramref name="max"/> alert times switched on, the earliest of the day first, as a smaller plan
    /// allows. A switched-off slot that was waiting to be prepared goes back to idle. A bigger plan switches nothing
    /// on: the user chooses their extra times.
    /// </summary>
    private async Task LimitSlotsAsync(Guid userId, int max, CancellationToken ct)
    {
        var enabled = (await db.NotificationSchedules.Where(s => s.UserId == userId && s.IsEnabled).ToListAsync(ct))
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

    private Task<string> PlanCodeAsync(short planId, CancellationToken ct) =>
        db.Plans.Where(p => p.Id == planId).Select(p => p.Code).SingleAsync(ct);

    private static object Snapshot(User u, string plan) => new { u.Email, u.FullName, Plan = plan, u.Role, u.IsActive };

    private static Outcome<AdminUserDetails> Fail(int status, string title) => Outcome<AdminUserDetails>.Fail(status, title);

    /// <summary>The list row, with the plan, primary role and failed emails as subqueries of the same statement.</summary>
    private IQueryable<AdminUserRow> Rows(IQueryable<User> users, DateTimeOffset since) =>
        from u in users
        join p in db.Plans on u.PlanId equals p.Id
        select new AdminUserRow(
            u.Id, u.FullName, u.Email, u.Username, p.Code, u.Role == "admin",
            !u.IsActive ? "disabled"
            : u.UnsubscribedAt != null ? "unsubscribed"
            : !u.OnboardingCompleted ? "onboarding"
            : "active",
            u.AlertsEnabled, u.GoogleSub != null, u.PasswordHash != null,
            (from ur in db.UserRoles
             join r in db.Roles on ur.RoleId equals r.Id
             where ur.UserId == u.Id && ur.IsPrimary
             select r.Name).FirstOrDefault(),
            db.EmailDeliveries.Count(e => e.UserId == u.Id && FailedStatuses.Contains(e.Status) && e.QueuedAt >= since),
            u.CreatedAt, u.LastLoginAt);
}
