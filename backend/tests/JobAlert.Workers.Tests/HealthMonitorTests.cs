using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Monitoring;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Alerts;
using JobAlert.Workers.Fetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace JobAlert.Workers.Tests;

/// <summary>The monitor that emails the admins when something breaks, and its daily report.</summary>
[Collection(PostgresCollection.Name)]
public class HealthMonitorTests(PostgresFixture pg)
{
    /// <summary>14 Dec 2026 in India time (UTC+5:30).</summary>
    private static DateTimeOffset India(int hour, int minute) => new DateTimeOffset(2026, 12, 14, hour, minute, 0, TimeSpan.FromHours(5.5)).ToUniversalTime();

    private static readonly DateOnly Today = new(2026, 12, 14);

    private sealed class FakeSender : IEmailSender
    {
        public List<OutgoingEmail> Sent { get; } = [];

        /// <summary>The email provider is down: every email is refused for now.</summary>
        public bool Down { get; set; }

        public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct)
        {
            if (Down) return Task.FromResult(SendResult.Transient("provider down"));
            Sent.Add(email);
            return Task.FromResult(SendResult.Accepted());
        }
    }

    private sealed record Setup(AppDbContext Db, FakeSender Sender, FakeTimeProvider Clock, ApiErrorLog Errors, Guid UserId)
    {
        public HealthMonitor Monitor() => new(
            Db,
            new AdminAlerts(Db, Sender, Options.Create(new EmailOptions { FromAddress = "alerts@example.com", MessageIdDomain = "example.com" }),
                new ConfigurationBuilder().Build(), NullLogger<AdminAlerts>.Instance),
            Errors, Options.Create(new MonitorOptions()), Options.Create(new FetchOptions()), Clock, NullLogger<HealthMonitor>.Instance);

        public List<string> Subjects => Sender.Sent.Select(e => e.Subject).ToList();
    }

    private async Task<Setup> SetUpAsync(DateTimeOffset now)
    {
        var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        db.Users.Add(new User { Id = Guid.NewGuid(), GoogleSub = "a", Email = "admin@example.com", FullName = "Admin", Role = "admin" });
        var user = db.Users.Add(new User { Id = Guid.NewGuid(), GoogleSub = "r", Email = "ravi@example.com", FullName = "Ravi" }).Entity;
        await db.SaveChangesAsync();
        var clock = new FakeTimeProvider(now);
        return new Setup(db, new FakeSender(), clock, new ApiErrorLog(clock), user.Id);
    }

    private static FetchRun Run(string slot, string status, DateTimeOffset at) => new()
    {
        SlotType = slot, Status = status, StartedAt = at, FinishedAt = at.AddMinutes(2), CompaniesTotal = 10,
        CompaniesFailed = status == "failed" ? 10 : 0, JobsSeen = 200, JobsNew = 12,
    };

    private static EmailDelivery Email(Guid user, string slot, string status, DateOnly day, DateTimeOffset queued) => new()
    {
        UserId = user, SlotType = slot, LocalDate = day, PlanCode = "free", JobCount = 1, TotalMatches = 1,
        Status = status, QueuedAt = queued, NextAttemptAt = queued,
    };

    [Fact]
    public async Task Emails_a_missed_fetch_once()
    {
        var s = await SetUpAsync(India(6, 31)); // the 06:00 morning fetch is 31 minutes late

        Assert.Equal(["fetch-missed:morning:2026-12-14"], await s.Monitor().RunAsync(default));
        Assert.Equal(["[Fletchwisee] The morning fetch did not run"], s.Subjects);

        s.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Empty(await s.Monitor().RunAsync(default)); // still missing, but already emailed
        Assert.Single(s.Sender.Sent);
    }

    [Fact]
    public async Task An_alert_that_reached_no_admin_is_tried_again_on_the_next_check()
    {
        var s = await SetUpAsync(India(6, 31));
        s.Sender.Down = true;

        Assert.Empty(await s.Monitor().RunAsync(default));
        Assert.False(await s.Db.AdminAlerts.AnyAsync()); // the claim was removed

        s.Sender.Down = false;
        s.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(["fetch-missed:morning:2026-12-14"], await s.Monitor().RunAsync(default));
        Assert.Equal(["[Fletchwisee] The morning fetch did not run"], s.Subjects);
    }

    [Fact]
    public async Task Says_nothing_while_the_fetch_ran_or_is_not_late_yet()
    {
        var s = await SetUpAsync(India(6, 29));
        Assert.Empty(await s.Monitor().RunAsync(default)); // inside the 30 minute grace

        s.Db.FetchRuns.Add(Run("morning", "success", India(6, 0)));
        await s.Db.SaveChangesAsync();
        s.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Empty(await s.Monitor().RunAsync(default));
    }

    [Fact]
    public async Task Emails_stuck_queues_failing_emails_and_api_errors()
    {
        var now = India(5, 0); // before the morning slot, so no fetch is missed yet
        var s = await SetUpAsync(now);
        s.Db.FetchRuns.Add(Run("evening", "running", now.AddMinutes(-90)));
        s.Db.NotificationSchedules.Add(new NotificationSchedule
        {
            UserId = s.UserId, SlotType = "morning", LocalTime = new TimeOnly(6, 0), Status = "pending", NextRunAt = now.AddMinutes(-40),
        });
        s.Db.EmailDeliveries.Add(Email(s.UserId, "on_demand", "ready", Today, now.AddMinutes(-45)));
        for (var i = 1; i <= 10; i++)
            s.Db.EmailDeliveries.Add(Email(s.UserId, "morning", "failed", Today.AddDays(-i), now.AddMinutes(-i)));
        await s.Db.SaveChangesAsync();
        for (var i = 0; i < 5; i++) s.Errors.Record("GET", "/api/dashboard", 500, "NullReferenceException: boom");

        var keys = await s.Monitor().RunAsync(default);

        Assert.Equal(5, keys.Count);
        Assert.Contains(keys, k => k.StartsWith("fetch-stuck:"));
        Assert.Contains("prepare-late:2026-12-14T05", keys);
        Assert.Contains("send-late:2026-12-14T05", keys);
        Assert.Contains("emails-failing:2026-12-14T05", keys);
        Assert.Contains("api-errors:2026-12-14T05", keys);
        var api = s.Sender.Sent.Single(e => e.Subject.Contains("The API is failing"));
        Assert.Contains("GET /api/dashboard: 500 NullReferenceException: boom", api.TextBody);

        // A lasting problem is emailed again at most once an hour.
        s.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Empty(await s.Monitor().RunAsync(default));
        s.Clock.Advance(TimeSpan.FromMinutes(45));
        Assert.Contains("send-late:2026-12-14T06", await s.Monitor().RunAsync(default));
    }

    [Fact]
    public async Task Sends_the_daily_report_once_with_each_slot()
    {
        var s = await SetUpAsync(India(21, 5));
        s.Db.FetchRuns.AddRange(Run("morning", "success", India(6, 0)), Run("afternoon", "failed", India(12, 0)));
        s.Db.EmailDeliveries.AddRange(
            Email(s.UserId, "morning", "sent", Today, India(6, 5)),
            Email(s.UserId, "afternoon", "failed", Today, India(12, 5)));
        await s.Db.SaveChangesAsync();

        var keys = await s.Monitor().RunAsync(default);

        Assert.Equal(["fetch-missed:evening:2026-12-14", "daily-report:2026-12-14"], keys);
        var report = s.Sender.Sent.Last();
        Assert.Equal("[Fletchwisee] Daily report for 14 Dec: 3 problems, afternoon fetch failed, evening fetch did not run, 1 email failed", report.Subject);
        Assert.Contains("Morning (06:00): Success. 12 new jobs in 200 checked, from 10 companies.\n    1 email sent\n", report.TextBody);
        Assert.Contains("No emails sent, 1 failed", report.TextBody);
        Assert.Contains("Evening (17:00): Did not run. No jobs were fetched.", report.TextBody);
        Assert.Contains("- The evening fetch did not run (Still open)", report.TextBody);
        Assert.Contains("3 problems today", report.HtmlBody);
        Assert.Contains("The evening fetch did not run, so users got no evening alert.", report.HtmlBody);

        s.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Empty(await s.Monitor().RunAsync(default));
    }

    [Fact]
    public async Task A_missed_fetch_that_ran_later_is_settled_in_the_report_and_other_alerts_are_not()
    {
        var s = await SetUpAsync(India(21, 0));
        s.Db.FetchRuns.AddRange(Run("morning", "success", India(9, 0)), Run("afternoon", "success", India(12, 0)), Run("evening", "success", India(17, 0)));
        s.Db.AdminAlerts.Add(new AdminAlert { Key = "fetch-missed:morning:2026-12-14", Subject = "The morning fetch did not run", SentAt = India(6, 31) });
        await s.Db.SaveChangesAsync();

        await s.Monitor().RunAsync(default);
        var report = s.Sender.Sent.Single();
        Assert.Equal("[Fletchwisee] Daily report for 14 Dec: all clear", report.Subject);
        Assert.Contains("- The morning fetch did not run (Ran later)", report.TextBody);

        await s.Db.AdminAlerts.Where(a => a.Key.StartsWith("daily-report:")).ExecuteDeleteAsync();
        s.Db.ChangeTracker.Clear();
        s.Db.AdminAlerts.Add(new AdminAlert { Key = "api-errors:2026-12-14T14", Subject = "The API is failing", SentAt = India(14, 5) });
        await s.Db.SaveChangesAsync();
        await s.Monitor().RunAsync(default);
        Assert.Equal("[Fletchwisee] Daily report for 14 Dec: 1 problem, 1 other alert", s.Sender.Sent.Last().Subject);
        Assert.Contains("- The API is failing (at 14:05)", s.Sender.Sent.Last().TextBody);
    }

    [Fact]
    public async Task A_good_day_is_all_clear()
    {
        var s = await SetUpAsync(India(21, 0));
        s.Db.FetchRuns.AddRange(Run("morning", "success", India(6, 0)), Run("afternoon", "partial", India(12, 0)), Run("evening", "success", India(17, 0)));
        s.Db.EmailDeliveries.Add(Email(s.UserId, "evening", "sent", Today, India(17, 5)));
        await s.Db.SaveChangesAsync();

        Assert.Equal(["daily-report:2026-12-14"], await s.Monitor().RunAsync(default));
        Assert.Equal("[Fletchwisee] Daily report for 14 Dec: all clear", s.Sender.Sent.Single().Subject);
    }
}
