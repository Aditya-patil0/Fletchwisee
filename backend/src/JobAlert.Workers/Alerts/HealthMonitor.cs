using System.Globalization;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Monitoring;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Fetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace JobAlert.Workers.Alerts;

/// <summary>A problem the monitor found. <paramref name="Key"/> decides how often it may be emailed.</summary>
public sealed record MonitorProblem(string Key, string Subject, IReadOnlyList<string> Lines);

/// <summary>
/// Looks for problems that need a person and emails the admins through <see cref="AdminAlerts"/>, and sends a daily
/// report on the three alert slots. Run every few minutes by <see cref="MonitorWorker"/>.
/// </summary>
/// <remarks>
/// <para>Checks: a slot's fetch that did not start <see cref="MonitorOptions.GraceMinutes"/> after its time; a fetch
/// run stuck in "running"; alerts waiting to be prepared, or emails waiting to be sent, for longer than
/// <see cref="MonitorOptions.BacklogMinutes"/>; many failed emails in the last hour; many API server errors.</para>
/// <para>Each problem has a key (per slot and day, per run, or per hour), stored in <c>admin_alerts</c> before the
/// email goes out. A stored key is never emailed again, so a lasting problem is emailed at most once an hour and a
/// missed fetch once a day, even with several servers or after a restart. The company failures and failed runs
/// that the fetch worker already reports are not repeated here.</para>
/// <para>Uses the app clock; the checks work in minutes, so a few seconds of drift do not matter.</para>
/// </remarks>
public sealed class HealthMonitor(
    AppDbContext db, AdminAlerts alerts, ApiErrorLog apiErrors, IOptions<MonitorOptions> options,
    IOptions<FetchOptions> fetch, TimeProvider clock, ILogger<HealthMonitor> logger)
{
    private static readonly string[] BadEmailStatuses = ["failed", "bounced", "complained"];

    /// <summary>Runs every check and the daily report when due. Returns the keys of the alerts it emailed.</summary>
    public async Task<IReadOnlyList<string>> RunAsync(CancellationToken ct)
    {
        var o = options.Value;
        var now = clock.GetUtcNow().ToUniversalTime();
        var zone = FindZone(fetch.Value.TimeZone);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = DateOnly.FromDateTime(local.DateTime);
        var dayStart = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local.Date, zone), TimeSpan.Zero);
        var hour = local.ToString("yyyy-MM-dd'T'HH", CultureInfo.InvariantCulture);

        var problems = new List<MonitorProblem>();
        var runs = await db.FetchRuns.AsNoTracking()
            .Where(r => r.StartedAt >= dayStart || r.Status == "running")
            .Select(r => new { r.Id, r.SlotType, r.Status, r.StartedAt })
            .ToListAsync(ct);

        // 1. A slot's fetch that has not started well after its time.
        var slotTimes = SlotScheduler.ParseSlotTimes(fetch.Value);
        for (var i = 0; i < slotTimes.Length; i++)
        {
            var slot = SlotScheduler.SlotTypes[i];
            if (TimeOnly.FromDateTime(local.DateTime) < slotTimes[i].AddMinutes(o.GraceMinutes)) continue;
            if (runs.Any(r => r.SlotType == slot && r.StartedAt >= dayStart)) continue;
            problems.Add(new($"fetch-missed:{slot}:{today:yyyy-MM-dd}", $"The {slot} fetch did not run",
            [
                $"The {slot} fetch was due at {slotTimes[i]:HH\\:mm} and has not started {o.GraceMinutes} minutes later.",
                "Users get no new jobs for this slot. Check that the backend is running with Workers:Enabled, or run the slot again from the admin Health page.",
            ]));
        }

        // 2. A run stuck in "running".
        foreach (var run in runs.Where(r => r.Status == "running" && r.StartedAt < now.AddMinutes(-o.FetchStuckMinutes)))
            problems.Add(new($"fetch-stuck:{run.Id}", $"The {run.SlotType} fetch is stuck",
            [
                $"Fetch run {run.Id} started {(int)(now - run.StartedAt).TotalMinutes} minutes ago and has not finished.",
                "Startup recovery marks it failed when the backend restarts.",
            ]));

        // 3. Alerts waiting to be prepared, and emails waiting to be sent.
        var lateBefore = now.AddMinutes(-o.BacklogMinutes);
        var latePrepare = await db.NotificationSchedules
            .CountAsync(s => s.Status == "pending" && s.NextRunAt < lateBefore, ct);
        if (latePrepare > 0)
            problems.Add(new($"prepare-late:{hour}", "Alert emails are not being prepared",
            [
                $"{latePrepare} alert(s) have waited more than {o.BacklogMinutes} minutes to be prepared.",
                "The prepare worker may be stopped or failing. Check the backend logs.",
            ]));

        var lateSend = await db.EmailDeliveries
            .CountAsync(e => e.Status == "ready" && e.NextAttemptAt < lateBefore, ct);
        if (lateSend > 0)
            problems.Add(new($"send-late:{hour}", "Emails are waiting to be sent",
            [
                $"{lateSend} email(s) have waited more than {o.BacklogMinutes} minutes to be sent.",
                "The send worker may be stopped, the email provider may be down, or today's Send:DailyLimit is reached.",
            ]));

        // 4. Many failed emails in the last hour.
        var hourAgo = now.AddHours(-1);
        var failed = await db.EmailDeliveries
            .CountAsync(e => e.QueuedAt >= hourAgo && BadEmailStatuses.Contains(e.Status), ct);
        if (failed >= o.FailedEmailThreshold)
            problems.Add(new($"emails-failing:{hour}", "Many emails are failing",
            [
                $"{failed} emails failed, bounced or were marked as spam in the last hour.",
                "Check the email provider and the sending domain. The admin Users page lists who was affected.",
            ]));

        // 5. API server errors.
        var errors = apiErrors.Since(now.AddMinutes(-o.ApiErrorWindowMinutes));
        if (errors.Count >= o.ApiErrorThreshold)
            problems.Add(new($"api-errors:{hour}", "The API is failing",
            [
                $"{errors.Count} requests ended in a server error in the last {o.ApiErrorWindowMinutes} minutes. The latest:",
                .. errors.TakeLast(5).Reverse().Select(e =>
                    $"{e.At:HH:mm} UTC {e.Method} {e.Path}: {e.Status}{(e.Error is null ? "" : " " + Shorten(e.Error))}"),
            ]));

        var sent = new List<string>();
        foreach (var p in problems)
            if (await ClaimAsync(p.Key, p.Subject, now, ct) && await SendOrReleaseAsync(p.Key, p.Subject, p.Lines, ct))
                sent.Add(p.Key);

        // 6. The daily report, once a day after its time.
        if (TimeOnly.TryParseExact(o.DailyReportTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var reportAt)
            && TimeOnly.FromDateTime(local.DateTime) >= reportAt)
        {
            var key = $"daily-report:{today:yyyy-MM-dd}";
            if (!await db.AdminAlerts.AnyAsync(a => a.Key == key, ct))
            {
                var (subject, lines) = await DailyReportAsync(today, dayStart, now, slotTimes, ct);
                if (await ClaimAsync(key, subject, now, ct) && await SendOrReleaseAsync(key, subject, lines, ct))
                    sent.Add(key);
            }
        }
        return sent;
    }

    /// <summary>What happened to each slot today: its fetch and its emails, plus everything else worth a look.</summary>
    private async Task<(string Subject, List<string> Lines)> DailyReportAsync(
        DateOnly today, DateTimeOffset dayStart, DateTimeOffset now, TimeOnly[] slotTimes, CancellationToken ct)
    {
        var runs = await db.FetchRuns.AsNoTracking()
            .Where(r => r.StartedAt >= dayStart)
            .OrderBy(r => r.StartedAt)
            .Select(r => new { r.SlotType, r.Status, r.JobsSeen, r.JobsNew, r.CompaniesFailed, r.CompaniesTotal })
            .ToListAsync(ct);
        var emails = await db.EmailDeliveries.AsNoTracking()
            .Where(e => e.LocalDate == today)
            .GroupBy(e => new { e.SlotType, e.Status })
            .Select(g => new { g.Key.SlotType, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);
        var problemsToday = await db.AdminAlerts.AsNoTracking()
            .Where(a => a.SentAt >= dayStart && !a.Key.StartsWith("daily-report:"))
            .OrderBy(a => a.SentAt)
            .Select(a => a.Subject)
            .ToListAsync(ct);
        var failedSchedules = await db.NotificationSchedules.CountAsync(s => s.Status == "failed", ct);
        var failingCompanies = await db.Companies.CountAsync(c => c.IsActive && c.LastFetchStatus == "failed", ct);
        var newUsers = await db.Users.CountAsync(u => u.CreatedAt >= dayStart, ct);
        var payments = await db.Payments.CountAsync(p => p.CreatedAt >= dayStart && p.Status == "captured", ct);
        var apiErrorCount = apiErrors.Since(dayStart).Count;

        var issues = new List<string>();
        var lines = new List<string>();
        for (var i = 0; i < slotTimes.Length; i++)
        {
            var slot = SlotScheduler.SlotTypes[i];
            var name = char.ToUpperInvariant(slot[0]) + slot[1..];
            var run = runs.LastOrDefault(r => r.SlotType == slot);
            if (run is null)
            {
                lines.Add($"{name} ({slotTimes[i]:HH\\:mm}): the fetch did not run.");
                issues.Add($"{slot} fetch did not run");
            }
            else
            {
                lines.Add($"{name} ({slotTimes[i]:HH\\:mm}): fetch {run.Status}, {run.JobsNew} new of {run.JobsSeen} jobs, "
                    + $"{run.CompaniesFailed} of {run.CompaniesTotal} companies failed.");
                if (run.Status is "failed" or "running") issues.Add($"{slot} fetch {run.Status}");
            }
            lines.Add("    Emails: " + EmailLine(slot));
        }
        if (emails.Any(e => e.SlotType == NotificationSchedule.OnDemand))
            lines.Add("On-demand emails: " + EmailLine(NotificationSchedule.OnDemand));

        var bad = emails.Where(e => BadEmailStatuses.Contains(e.Status)).Sum(e => e.Count);
        if (bad > 0) issues.Add($"{bad} email(s) failed");
        if (problemsToday.Count > 0) issues.Add($"{problemsToday.Count} alert(s) today");

        lines.Add("");
        lines.Add($"Alert times marked failed: {failedSchedules}. Companies failing: {failingCompanies}.");
        lines.Add($"API server errors today (this server, since its last start): {apiErrorCount}.");
        lines.Add($"New users today: {newUsers}. Payments today: {payments}.");
        if (problemsToday.Count > 0)
        {
            lines.Add("");
            lines.Add("Alerts sent today:");
            lines.AddRange(problemsToday.Select(s => "- " + s));
        }

        var date = today.ToString("d MMM", CultureInfo.InvariantCulture);
        var subject = issues.Count == 0
            ? $"Daily report for {date}: all clear"
            : $"Daily report for {date}: {string.Join(", ", issues)}";
        return (subject, lines);

        string EmailLine(string slot)
        {
            var counts = emails.Where(e => e.SlotType == slot).ToDictionary(e => e.Status, e => e.Count);
            int Get(string s) => counts.GetValueOrDefault(s);
            return $"{Get("sent")} sent, {Get("ready") + Get("sending")} waiting, {Get("failed")} failed, "
                + $"{Get("bounced") + Get("complained")} bounced or marked as spam.";
        }
    }

    /// <summary>
    /// Emails a claimed alert. When it reached no admin (the provider is down, email is not set up, or there is no
    /// admin), the claim is removed, so the next check tries again instead of losing the alert.
    /// </summary>
    private async Task<bool> SendOrReleaseAsync(string key, string subject, IReadOnlyList<string> lines, CancellationToken ct)
    {
        if (await alerts.SendAsync(subject, lines, ct) > 0) return true;
        await db.AdminAlerts.Where(a => a.Key == key).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        logger.LogWarning("Admin alert {Key} reached no admin; it is tried again on the next check", key);
        return false;
    }

    /// <summary>Stores the alert's key. False when it is already stored, so the alert was emailed before.</summary>
    private async Task<bool> ClaimAsync(string key, string subject, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.AdminAlerts.AnyAsync(a => a.Key == key, ct)) return false;
        db.AdminAlerts.Add(new AdminAlert { Key = key, Subject = Shorten(subject, 300), SentAt = now });
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear(); // another server claimed it first
            return false;
        }
    }

    private static string Shorten(string text, int max = 160) => text.Length <= max ? text : text[..(max - 1)] + "…";

    private TimeZoneInfo FindZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            logger.LogWarning("Fetch:TimeZone {Zone} is not known; the monitor uses Asia/Kolkata", id);
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
    }
}
