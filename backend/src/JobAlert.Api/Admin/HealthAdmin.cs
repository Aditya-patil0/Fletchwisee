using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

public record UserCounts(int Total, int Active, int Onboarding, int Unsubscribed, int Disabled, int Admins);

public record CompanyCounts(int Total, int Active, int Inactive, int Failing);

public record FetchRunDto(
    long Id, string Slot, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string Status,
    int CompaniesTotal, int CompaniesFailed, int JobsSeen, int JobsNew, string? ErrorSummary);

/// <summary>Emails in the chosen period by status, and how close the daily cap is.</summary>
public record EmailHealth(Dictionary<string, int> ByStatus, int SentLast24h, int DailyLimit, int? OldestReadyMinutes);

/// <summary>One thing an admin should look at. Severity is "error", "warning" or "info".</summary>
public record AttentionItem(string Kind, string Severity, string Message, string? EntityType, string? EntityId);

/// <summary>An alert the health monitor emailed to the admins.</summary>
public record AlertSent(string Subject, DateTimeOffset At);

public record HealthDto(
    DateTimeOffset GeneratedAt, int Days, bool WorkersEnabled, bool EmailConfigured,
    UserCounts Users, Dictionary<string, int> UsersByPlan, CompanyCounts Companies,
    FetchRunDto? LastRun, List<FetchRunDto> RecentRuns,
    Dictionary<string, int> Schedule, EmailHealth Emails,
    List<AttentionItem> Attention, List<ActivityEntry> RecentActivity, List<AlertSent> RecentAlerts);

/// <summary>
/// What an admin needs to see at a glance: counts, the last fetch runs, the two work queues, and a list of what
/// needs attention. A fixed number of queries, whatever the amount of data.
/// </summary>
public sealed class HealthAdmin(AppDbContext db, ActivityAdmin activityLog, IConfiguration configuration)
{
    private const int RecentRunCount = 10;
    private const int FailingListLimit = 20;

    public async Task<HealthDto> GetAsync(int? days, CancellationToken ct)
    {
        var period = Math.Clamp(days ?? 7, 1, 90);
        var now = DateTimeOffset.UtcNow;
        var since = now.AddDays(-period);
        var failureThreshold = configuration.GetValue("Fetch:FailureFlagThreshold", 5);
        var stuckBefore = now.AddMinutes(-configuration.GetValue("Recovery:StuckAfterMinutes", 15));
        var orphanRunBefore = now.AddMinutes(-configuration.GetValue("Fetch:OrphanRunAfterMinutes", 60));
        var dailyLimit = configuration.GetValue("Send:DailyLimit", 300);
        var workersEnabled = configuration.GetValue<bool>("Workers:Enabled");
        var emailConfigured = !string.IsNullOrWhiteSpace(configuration["Email:FromAddress"])
                              && !string.IsNullOrWhiteSpace(configuration["Email:MessageIdDomain"]);

        var userCounts = await db.Users.AsNoTracking().GroupBy(_ => 1).Select(g => new UserCounts(
                g.Count(),
                g.Count(u => u.IsActive && u.UnsubscribedAt == null && u.OnboardingCompleted),
                g.Count(u => u.IsActive && u.UnsubscribedAt == null && !u.OnboardingCompleted),
                g.Count(u => u.IsActive && u.UnsubscribedAt != null),
                g.Count(u => !u.IsActive),
                g.Count(u => u.Role == "admin")))
            .SingleOrDefaultAsync(ct) ?? new UserCounts(0, 0, 0, 0, 0, 0);

        var plans = await db.Plans.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        var byPlan = await db.Users.AsNoTracking().GroupBy(u => u.PlanId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var usersByPlan = plans.ToDictionary(p => p.Value, p => byPlan.FirstOrDefault(x => x.Key == p.Key)?.Count ?? 0);

        var jobApis = await db.JobApis.AsNoTracking().OrderBy(a => a.Code).ToListAsync(ct);
        var readBoards = jobApis.Where(a => JobApi.Boards.Contains(a.Code) && a.IsEnabled).Select(a => a.Code).ToList();
        var searchApis = jobApis.Where(a => !JobApi.Boards.Contains(a.Code) && a.IsEnabled).ToList();

        // Only companies with a board: the ones the job search APIs brought are not fetched themselves.
        var companyCounts = await db.Companies.AsNoTracking().Where(c => c.AtsType != Company.FromApi).GroupBy(_ => 1).Select(g => new CompanyCounts(
                g.Count(),
                g.Count(c => c.IsActive),
                g.Count(c => !c.IsActive),
                g.Count(c => c.IsActive && c.ConsecutiveFailures >= failureThreshold)))
            .SingleOrDefaultAsync(ct) ?? new CompanyCounts(0, 0, 0, 0);
        var failing = await db.Companies.AsNoTracking()
            .Where(c => readBoards.Contains(c.AtsType) && c.IsActive && c.ConsecutiveFailures >= failureThreshold)
            .OrderByDescending(c => c.ConsecutiveFailures).ThenBy(c => c.Name).Take(FailingListLimit)
            .Select(c => new { c.Id, c.Name, c.ConsecutiveFailures, c.LastError }).ToListAsync(ct);

        var hasBoardToRead = await db.Companies.AnyAsync(c => c.IsActive && readBoards.Contains(c.AtsType), ct);

        var runs = await db.FetchRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id)
            .Take(RecentRunCount)
            .Select(r => new FetchRunDto(r.Id, r.SlotType, r.StartedAt, r.FinishedAt, r.Status, r.CompaniesTotal,
                r.CompaniesFailed, r.JobsSeen, r.JobsNew, r.ErrorSummary))
            .ToListAsync(ct);

        var schedule = await db.NotificationSchedules.AsNoTracking().GroupBy(s => s.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var stuckSchedule = await db.NotificationSchedules.CountAsync(s => s.Status == "processing" && s.LockedAt < stuckBefore, ct);

        var emailsByStatus = await db.EmailDeliveries.AsNoTracking().Where(e => e.QueuedAt >= since)
            .GroupBy(e => e.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var sentLast24h = await db.EmailDeliveries.CountAsync(e => e.SentAt >= now.AddHours(-24), ct);
        var stuckEmails = await db.EmailDeliveries.CountAsync(e => e.Status == "sending" && e.LockedAt < stuckBefore, ct);
        var oldestReady = await db.EmailDeliveries.Where(e => e.Status == "ready").MinAsync(e => (DateTimeOffset?)e.QueuedAt, ct);

        // What the alert times of all users add up to. Every alert sends an email, also one without new jobs.
        var emailsPerDay = await (
            from s in db.NotificationSchedules
            join u in db.Users on s.UserId equals u.Id
            where s.IsEnabled && s.SlotType != NotificationSchedule.OnDemand
                  && u.IsActive && u.AlertsEnabled && u.OnboardingCompleted && u.UnsubscribedAt == null
            select s.Id).CountAsync(ct);

        // Payments Razorpay took that no plan was given for: no user found, or an amount that is not the plan price.
        var unmatchedPayments = await db.Payments.CountAsync(p => p.Status == "review", ct);

        var activity = await activityLog.LatestAsync(5, ct);
        var alerts = await db.AdminAlerts.AsNoTracking()
            .Where(a => a.SentAt >= since)
            .OrderByDescending(a => a.SentAt).Take(10)
            .Select(a => new AlertSent(a.Subject, a.SentAt))
            .ToListAsync(ct);

        var attention = new List<AttentionItem>();
        if (!workersEnabled)
            attention.Add(new("workers-disabled", "warning", "The workers are switched off (Workers:Enabled), so nothing is fetched or sent.", null, null));
        if (workersEnabled && !emailConfigured)
            attention.Add(new("email-not-configured", "error", "Email:FromAddress or Email:MessageIdDomain is empty, so the send worker sends nothing.", null, null));
        // Adzuna needs two: the app id and the key.
        static bool HasKeys(JobApi a) => a.ApiKeyEncrypted is not null && (a.Code != JobApi.Adzuna || a.AppIdEncrypted is not null);
        if (!hasBoardToRead && !searchApis.Any(HasKeys))
            attention.Add(new("no-active-companies", "warning", "There is no active company and no job API with a key, so the fetch worker has nothing to read.", null, null));
        foreach (var api in searchApis.Where(a => a.LastStatus == "failed"))
            attention.Add(new("job-api-failing", "error",
                $"{JobApi.NameOf(api.Code)} failed in the last {(api.ConsecutiveFailures == 1 ? "run" : $"{api.ConsecutiveFailures} runs")}{(api.LastError is null ? "" : ": " + api.LastError)}", "job_api", api.Code));
        if (searchApis.Where(a => !HasKeys(a)).Select(a => JobApi.NameOf(a.Code)).ToList() is { Count: > 0 } withoutKey)
            attention.Add(new("job-api-no-key", "info", $"{string.Join(", ", withoutKey)}: no key yet, so not used. Enter it under Settings.", "job_api", null));
        foreach (var c in failing)
            attention.Add(new("company-failing", "error",
                $"{c.Name} failed {c.ConsecutiveFailures} fetches in a row{(c.LastError is null ? "" : ": " + c.LastError)}", "company", c.Id.ToString()));
        if (runs.FirstOrDefault() is { Status: "failed" } lastRun)
            attention.Add(new("fetch-run-failed", "error", $"The last fetch run ({lastRun.Slot}) failed. {lastRun.ErrorSummary}".Trim(), "fetch_run", lastRun.Id.ToString()));
        foreach (var run in runs.Where(r => r.Status == "running" && r.StartedAt < orphanRunBefore))
            attention.Add(new("fetch-run-stuck", "error", $"A fetch run ({run.Slot}) has been running since {run.StartedAt:u}.", "fetch_run", run.Id.ToString()));
        if (stuckSchedule > 0)
            attention.Add(new("schedule-stuck", "warning", $"{stuckSchedule} alert slot(s) have been processing for too long.", null, null));
        if (stuckEmails > 0)
            attention.Add(new("emails-stuck", "warning", $"{stuckEmails} email(s) have been sending for too long.", null, null));
        if (schedule.GetValueOrDefault("failed") is > 0 and var failedSlots)
            attention.Add(new("schedule-failed", "warning", $"{failedSlots} alert slot(s) failed and wait for the next fetch run.", null, null));
        if (emailsByStatus.GetValueOrDefault("failed") is > 0 and var failedEmails)
            attention.Add(new("emails-failed", "warning", $"{failedEmails} email(s) failed in the last {period} days.", null, null));
        if (unmatchedPayments > 0)
            attention.Add(new("payment-unmatched", "error",
                $"{unmatchedPayments} payment(s) were taken but no plan was given. Find the user and set their plan on the Users page.", "payment", null));
        if (sentLast24h >= dailyLimit)
            attention.Add(new("daily-limit", "warning", $"The daily email limit ({dailyLimit}) is reached; the rest waits.", null, null));
        if (emailsPerDay > dailyLimit)
            attention.Add(new("daily-limit-low", "warning",
                $"Users' alerts need {emailsPerDay} emails a day, but Send:DailyLimit is {dailyLimit}. Some users get none. Raise the plan at the email provider, then the limit.", null, null));

        return new HealthDto(
            now, period, workersEnabled, emailConfigured, userCounts, usersByPlan, companyCounts,
            runs.FirstOrDefault(), runs, schedule,
            new EmailHealth(emailsByStatus, sentLast24h, dailyLimit, oldestReady is null ? null : (int)(now - oldestReady.Value).TotalMinutes),
            attention, activity, alerts);
    }
}
