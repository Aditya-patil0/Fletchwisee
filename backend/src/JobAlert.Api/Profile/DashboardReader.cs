using JobAlert.Api.Controllers;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Infrastructure.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Profile;

/// <summary>
/// Loads the whole dashboard with at most five queries, however much data the user has. All of them use an
/// index and read only the columns that are shown.
/// </summary>
public class DashboardReader(AppDbContext db, PhoneProtector phones, IOptions<RazorpayOptions> razorpay)
{
    private const int MaxJobs = 100;
    private const int MaxMarkedJobs = 200;
    private const int MaxAlerts = 5;
    private const int SummaryLength = 400;

    /// <summary>Jobs first seen longer ago are not fresh any more. It also limits how far the query looks back.</summary>
    private static readonly TimeSpan MaxJobAge = TimeSpan.FromDays(30);

    public async Task<Dashboard> GetAsync(Guid userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        // The collections are tiny (2 roles, 4 company types), so one joined query beats three separate ones.
        var row = await (
            from u in db.Users.AsNoTracking()
            join plan in db.Plans on u.PlanId equals plan.Id
            join p in db.UserPreferences on u.Id equals p.UserId into found
            from p in found.DefaultIfEmpty()
            where u.Id == userId
            select new
            {
                User = new CurrentUser(
                    u.Id, u.Email, u.FullName, u.AvatarUrl, plan.Code, u.Role, u.OnboardingCompleted),
                u.PhoneEncrypted, u.PhoneCountry, u.PhoneOnWhatsApp, u.City, u.LinkedinUrl, u.Photo,
                // Unsubscribing from an email stops the alerts too, so the switch shows them as off.
                AlertsEnabled = u.AlertsEnabled && u.UnsubscribedAt == null,
                Unsubscribed = u.UnsubscribedAt != null,
                // The times that are switched on, earliest first, in the same statement.
                AlertSlots = db.NotificationSchedules.Where(s => s.UserId == u.Id && s.IsEnabled && s.SlotType != NotificationSchedule.OnDemand)
                    .OrderBy(s => s.LocalTime).Select(s => s.SlotType).ToList(),
                // An on-demand email that was asked for and is not sent yet, in the same statement.
                OnDemandPending = db.NotificationSchedules.Any(s => s.UserId == u.Id && s.SlotType == NotificationSchedule.OnDemand
                                                                   && (s.Status == "pending" || s.Status == "processing"))
                                  || db.EmailDeliveries.Any(e => e.UserId == u.Id && e.SlotType == NotificationSchedule.OnDemand
                                                                 && (e.Status == "ready" || e.Status == "sending")),
                Preferences = p,
                Roles = (from ur in db.UserRoles
                         join r in db.Roles on ur.RoleId equals r.Id
                         where ur.UserId == u.Id
                         orderby ur.IsPrimary descending
                         select new { r.Id, r.Name }).ToList(),
                // The paid plan that is running, in the same statement.
                Subscription = (from s in db.Subscriptions
                                join sp in db.Plans on s.PlanId equals sp.Id
                                where s.UserId == u.Id && s.Status != "expired"
                                      // One whose renewal is still open is shown too, so the user can cancel it.
                                      && (s.CurrentPeriodEnd > now || s.Status != "cancelled")
                                orderby s.CurrentPeriodEnd descending
                                select new { sp.Code, s.Status, s.CurrentPeriodEnd, s.CancelAtPeriodEnd }).FirstOrDefault(),
                // The plans, in the same statement: three small rows.
                Plans = db.Plans.Where(p => p.IsActive).OrderBy(p => p.PriceInr).ThenBy(p => p.Id)
                    .Select(p => new PlanDetails(p.Code, p.Name, p.PriceInr, p.MaxSlotsPerDay, p.MaxJobsPerEmail, p.AllowsOnDemand))
                    .ToList(),
                // The profile limits, in the same statement: a few small rows, missing ones use the defaults.
                LimitRows = db.AppLimits.ToList(),
                CompanyTypes = (from ut in db.UserCompanyTypes
                                join t in db.CompanyTypes on ut.CompanyTypeId equals t.Id
                                where ut.UserId == u.Id
                                orderby t.Id
                                select new { t.Id, t.Code }).ToList(),
            }).SingleAsync(ct);

        var roleNames = await db.Roles.AsNoTracking()
            .Where(r => r.IsActive).OrderBy(r => r.SortOrder).ThenBy(r => r.Name).Select(r => r.Name).ToListAsync(ct);

        var preferences = row.Preferences;
        var dashboard = new Dashboard(
            row.User,
            row.City is null ? null : new ProfileDetails(
                row.User.FullName ?? "", phones.Read(row.PhoneEncrypted, userId), row.PhoneCountry ?? "IN",
                row.PhoneOnWhatsApp, row.City, row.LinkedinUrl, row.Photo),
            preferences is null || row.Roles.Count == 0 ? null : new PreferenceDetails(
                row.Roles[0].Name, row.Roles.ElementAtOrDefault(1)?.Name, preferences.WorkModes, preferences.PreferredLocations),
            preferences?.Experience is null ? null : new SkillDetails(
                preferences.Skills, preferences.Experience, row.CompanyTypes.Select(t => t.Code).ToArray(), preferences.DreamCompanies, preferences.Qualification ?? ""),
            row.AlertsEnabled, row.Unsubscribed, row.AlertSlots, roleNames, [], false, [],
            new BillingDetails(
                razorpay.Value.AvailablePlans,
                row.Subscription is null ? null : new SubscriptionDetails(
                    row.Subscription.Code, row.Subscription.Status, row.Subscription.CurrentPeriodEnd, row.Subscription.CancelAtPeriodEnd),
                row.Plans),
            ProfileLimits.From(row.LimitRows),
            row.OnDemandPending);
        if (!row.User.OnboardingCompleted || preferences is null) return dashboard;

        // One more than is shown, to know whether there are more without counting them all.
        var matching = Matching(preferences, row.Roles.Select(r => r.Id).ToArray(), row.CompanyTypes.Select(t => t.Id).ToArray(),
            row.PhoneCountry ?? RemoteRegions.DefaultCountry);
        var jobs = await SelectJobs(matching, userId, matches: true).Take(MaxJobs + 1).ToListAsync(ct);
        var hasMore = jobs.Count > MaxJobs;
        if (hasMore) jobs.RemoveAt(MaxJobs);

        // Saved and applied jobs stay visible when they no longer match, so they are loaded separately.
        var marked = await SelectJobs(
                db.Jobs.Where(j => db.UserJobs.Any(m => m.UserId == userId && m.JobId == j.Id)), userId, matches: false)
            .Take(MaxMarkedJobs).ToListAsync(ct);
        jobs.AddRange(marked.ExceptBy(jobs.Select(j => j.Id), j => j.Id).ToList());

        var alerts = await db.EmailDeliveries.AsNoTracking()
            .Where(e => e.UserId == userId && e.SentAt != null)
            .OrderByDescending(e => e.QueuedAt)
            .Take(MaxAlerts)
            .Select(e => new RecentAlert(e.Id, e.SlotType, e.SentAt!.Value, e.JobCount))
            .ToListAsync(ct);

        return dashboard with { Jobs = jobs, HasMoreJobs = hasMore, RecentAlerts = alerts };
    }

    /// <summary>
    /// The active jobs for these preferences, by the same rules as the email alerts. An empty filter means no
    /// filter, but a remote job must be open to the user's country, or name one of their cities.
    /// </summary>
    private IQueryable<Job> Matching(UserPreferences preferences, int[] roleIds, short[] companyTypeIds, string country)
    {
        var since = DateTimeOffset.UtcNow - MaxJobAge;
        var jobs = db.Jobs.Where(j =>
            j.IsActive && j.FirstSeenAt > since
            && db.JobRoleMatches.Any(m => m.JobId == j.Id && roleIds.Contains(m.RoleId))
            && db.Companies.Any(c => c.Id == j.CompanyId && c.IsActive && companyTypeIds.Contains(c.CompanyTypeId)));

        if (preferences.WorkModes is { Length: > 0 } workModes)
            jobs = jobs.Where(j => workModes.Contains(j.WorkMode));

        // "Pune, Maharashtra" is matched as "Pune", because job boards write "Pune, India".
        var cities = Patterns(preferences.PreferredLocations.Select(l => l.Split(',')[0]));
        var anyCity = cities.Length == 0;
        jobs = jobs.Where(j =>
            (j.WorkMode == "remote" ? j.RemoteCountries.Length == 0 || j.RemoteCountries.Contains(country) : anyCity)
            || cities.Any(c => EF.Functions.ILike(j.Location!, c)));

        var excluded = Patterns(preferences.ExcludedKeywords);
        if (excluded.Length > 0)
            jobs = jobs.Where(j => !excluded.Any(w => EF.Functions.ILike(j.Title, w)));
        return jobs;
    }

    /// <summary>ILIKE patterns that find the text anywhere, with its own % and _ taken literally.</summary>
    private static string[] Patterns(IEnumerable<string> values) =>
        values.Select(v => v.Trim()).Where(v => v.Length > 0)
            .Select(v => $"%{v.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%")
            .ToArray();

    /// <summary>Newest first, with what this user marked.</summary>
    private IQueryable<DashboardJob> SelectJobs(IQueryable<Job> jobs, Guid userId, bool matches) =>
        from job in jobs.AsNoTracking()
        join company in db.Companies on job.CompanyId equals company.Id
        join type in db.CompanyTypes on company.CompanyTypeId equals type.Id
        join m in db.UserJobs.Where(m => m.UserId == userId) on job.Id equals m.JobId into marks
        from mark in marks.DefaultIfEmpty()
        orderby job.FirstSeenAt descending, job.Id descending
        select new DashboardJob(
            job.Id, job.Title, company.Name, type.Code, job.Location, job.WorkMode, job.Url,
            job.DescriptionText == null ? null
                : job.DescriptionText!.Length > SummaryLength ? job.DescriptionText!.Substring(0, SummaryLength) + "…" : job.DescriptionText,
            job.PostedAt ?? job.FirstSeenAt,
            matches, mark != null && mark.IsSaved, mark != null && mark.AppliedAt != null);
}
