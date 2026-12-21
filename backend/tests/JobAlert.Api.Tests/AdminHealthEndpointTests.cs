using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminHealthEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/health";

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static string[] Kinds(JsonElement health) =>
        health.GetProperty("attention").EnumerateArray().Select(a => a.GetProperty("kind").GetString()!).ToArray();

    [Fact]
    public async Task Only_admins_can_use_it()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await api.SignedInClientAsync("asha")).GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task A_new_system_says_what_is_missing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var health = await Json(await admin.GetAsync(Url));

        Assert.False(health.GetProperty("workersEnabled").GetBoolean()); // the test host does not run the workers
        Assert.True(health.GetProperty("emailConfigured").GetBoolean());
        Assert.Equal(7, health.GetProperty("days").GetInt32());
        var users = health.GetProperty("users");
        Assert.Equal(1, users.GetProperty("total").GetInt32()); // the admin who is asking
        Assert.Equal(1, users.GetProperty("admins").GetInt32());
        Assert.Equal(1, users.GetProperty("onboarding").GetInt32());
        Assert.Equal(0, health.GetProperty("companies").GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, health.GetProperty("lastRun").ValueKind);
        Assert.Equal(["workers-disabled", "no-active-companies", "job-api-no-key"], Kinds(health));
        var plans = health.GetProperty("usersByPlan");
        Assert.Equal(1, plans.GetProperty("free").GetInt32());
        Assert.Equal(0, plans.GetProperty("premium").GetInt32());
    }

    [Fact]
    public async Task It_warns_before_users_go_without_email_because_the_daily_limit_is_too_low()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using (var db = api.NewContext())
        {
            var id = await db.Users.Select(u => u.Id).SingleAsync();
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.OnboardingCompleted, true));
            db.NotificationSchedules.AddRange(
                new NotificationSchedule { UserId = id, SlotType = "morning", LocalTime = new TimeOnly(7, 30) },
                new NotificationSchedule { UserId = id, SlotType = "evening", LocalTime = new TimeOnly(18, 30) },
                new NotificationSchedule { UserId = id, SlotType = "afternoon", LocalTime = new TimeOnly(13, 30), IsEnabled = false });
            await db.SaveChangesAsync();
        }
        Assert.DoesNotContain("daily-limit-low", Kinds(await Json(await admin.GetAsync(Url))));

        var configuration = api.Services.GetRequiredService<IConfiguration>();
        configuration["Send:DailyLimit"] = "1";
        var health = await Json(await admin.GetAsync(Url));

        Assert.Contains("daily-limit-low", Kinds(health));
        Assert.Contains("need 2 emails a day", health.ToString());
    }

    [Fact]
    public async Task It_reports_failing_companies_failed_runs_and_stuck_work()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await api.SignedInClientAsync("asha");
        var now = DateTimeOffset.UtcNow;
        await using (var db = api.NewContext())
        {
            var asha = await db.Users.SingleAsync(u => u.Email == "asha@example.com");
            await db.Users.Where(u => u.Id == asha.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.OnboardingCompleted, true).SetProperty(u => u.PlanId, (short)2));
            db.Companies.AddRange(
                new Company { Name = "Broken", AtsSlug = "broken", CompanyTypeId = 2, ConsecutiveFailures = 6, LastError = "NotFound" },
                new Company { Name = "Fine", AtsSlug = "fine", CompanyTypeId = 2 },
                new Company { Name = "Off", AtsSlug = "off", CompanyTypeId = 2, IsActive = false, ConsecutiveFailures = 9 });
            db.FetchRuns.AddRange(
                new FetchRun { SlotType = "morning", StartedAt = now.AddHours(-30), FinishedAt = now.AddHours(-30), Status = "success", CompaniesTotal = 2, JobsSeen = 10, JobsNew = 3 },
                new FetchRun { SlotType = "evening", StartedAt = now.AddHours(-2), FinishedAt = now.AddHours(-2), Status = "failed", CompaniesTotal = 2, CompaniesFailed = 2, ErrorSummary = "Broken: NotFound" });
            db.NotificationSchedules.AddRange(
                new NotificationSchedule { UserId = asha.Id, SlotType = "morning", LocalTime = new TimeOnly(7, 30), Status = "processing", LockedAt = now.AddHours(-1) },
                new NotificationSchedule { UserId = asha.Id, SlotType = "evening", LocalTime = new TimeOnly(18, 30), Status = "failed" });
            var date = DateOnly.FromDateTime(DateTime.UtcNow);
            db.EmailDeliveries.AddRange(
                new EmailDelivery { UserId = asha.Id, SlotType = "morning", LocalDate = date, PlanCode = "pro", Status = "sent", SentAt = now.AddMinutes(-10), QueuedAt = now.AddMinutes(-12) },
                new EmailDelivery { UserId = asha.Id, SlotType = "afternoon", LocalDate = date, PlanCode = "pro", Status = "sending", LockedAt = now.AddHours(-1), QueuedAt = now.AddHours(-1) },
                new EmailDelivery { UserId = asha.Id, SlotType = "evening", LocalDate = date, PlanCode = "pro", Status = "failed", QueuedAt = now.AddHours(-3) },
                new EmailDelivery { UserId = asha.Id, SlotType = "morning", LocalDate = date.AddDays(-20), PlanCode = "pro", Status = "failed", QueuedAt = now.AddDays(-20) });
            await db.SaveChangesAsync();
            await db.EmailDeliveries.Where(e => e.Status == "ready").ExecuteUpdateAsync(s => s.SetProperty(e => e.NextAttemptAt, now));
        }

        var health = await Json(await admin.GetAsync(Url));

        var users = health.GetProperty("users");
        Assert.Equal((2, 1, 1), (users.GetProperty("total").GetInt32(), users.GetProperty("active").GetInt32(), users.GetProperty("onboarding").GetInt32()));
        Assert.Equal(1, health.GetProperty("usersByPlan").GetProperty("pro").GetInt32());
        var companies = health.GetProperty("companies");
        Assert.Equal((3, 2, 1, 1), (companies.GetProperty("total").GetInt32(), companies.GetProperty("active").GetInt32(),
            companies.GetProperty("inactive").GetInt32(), companies.GetProperty("failing").GetInt32())); // an inactive company is not failing
        Assert.Equal("failed", health.GetProperty("lastRun").GetProperty("status").GetString());
        Assert.Equal(2, health.GetProperty("recentRuns").GetArrayLength());
        Assert.Equal(1, health.GetProperty("schedule").GetProperty("processing").GetInt32());
        var emails = health.GetProperty("emails");
        Assert.Equal(1, emails.GetProperty("byStatus").GetProperty("failed").GetInt32()); // the 20-day-old one is outside the 7 days
        Assert.Equal(1, emails.GetProperty("sentLast24h").GetInt32());
        Assert.Equal(300, emails.GetProperty("dailyLimit").GetInt32());

        var kinds = Kinds(health);
        Assert.Contains("company-failing", kinds);
        Assert.Contains("fetch-run-failed", kinds);
        Assert.Contains("schedule-stuck", kinds);
        Assert.Contains("schedule-failed", kinds);
        Assert.Contains("emails-stuck", kinds);
        Assert.Contains("emails-failed", kinds);
        Assert.DoesNotContain("no-active-companies", kinds);
        var failing = health.GetProperty("attention").EnumerateArray().Single(a => a.GetProperty("kind").GetString() == "company-failing");
        Assert.Contains("Broken", failing.GetProperty("message").GetString());
        Assert.Equal("error", failing.GetProperty("severity").GetString());
        Assert.Equal("company", failing.GetProperty("entityType").GetString());
    }

    [Fact]
    public async Task A_run_stuck_for_over_an_hour_and_old_ready_emails_are_shown()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var now = DateTimeOffset.UtcNow;
        await using (var db = api.NewContext())
        {
            var owner = await db.Users.SingleAsync();
            db.FetchRuns.Add(new FetchRun { SlotType = "morning", StartedAt = now.AddHours(-3), Status = "running" });
            db.EmailDeliveries.Add(new EmailDelivery
            {
                UserId = owner.Id, SlotType = "morning", LocalDate = DateOnly.FromDateTime(DateTime.UtcNow), PlanCode = "free",
                Status = "ready", NextAttemptAt = now, QueuedAt = now.AddMinutes(-90),
            });
            await db.SaveChangesAsync();
        }

        var health = await Json(await admin.GetAsync(Url + "?days=1000"));

        Assert.Contains("fetch-run-stuck", Kinds(health));
        Assert.Equal(90, health.GetProperty("days").GetInt32()); // clamped
        var minutes = health.GetProperty("emails").GetProperty("oldestReadyMinutes").GetInt32();
        Assert.InRange(minutes, 89, 92);
    }

    [Fact]
    public async Task Recent_activity_names_the_admin_and_the_number_of_queries_does_not_grow_with_the_data()
    {
        var connectionString = await pg.CreateDatabaseAsync();
        await using var api = new ApiFactory(connectionString);
        var counter = new CommandCounter();
        await using var counted = api.Counting(connectionString, counter);
        var client = counted.CreateClient();
        await client.PostAsJsonAsync("/api/auth/google", new { credential = "owner" });
        await client.GetAsync(Url);
        counter.Count = 0;
        var empty = await Json(await client.GetAsync(Url));
        var queriesEmpty = counter.Count;
        Assert.Equal(0, empty.GetProperty("recentActivity").GetArrayLength());

        for (var i = 0; i < 8; i++)
            await client.PostAsJsonAsync("/api/admin/companies", new { name = "C" + i, slug = "c" + i, companyTypeId = 2 });
        await using (var db = api.NewContext())
        {
            var now = DateTimeOffset.UtcNow;
            db.FetchRuns.AddRange(Enumerable.Range(0, 30).Select(i => new FetchRun { SlotType = "morning", StartedAt = now.AddHours(-i), FinishedAt = now, Status = "success" }));
            db.AdminAlerts.AddRange(Enumerable.Range(0, 12).Select(i => new AdminAlert { Key = "k" + i, Subject = "Alert " + i, SentAt = now.AddHours(-i) }));
            db.AdminAlerts.Add(new AdminAlert { Key = "old", Subject = "Old", SentAt = now.AddDays(-30) });
            await db.SaveChangesAsync();
        }
        counter.Count = 0;
        var full = await Json(await client.GetAsync(Url));

        Assert.Equal(queriesEmpty, counter.Count);
        Assert.Equal(5, full.GetProperty("recentActivity").GetArrayLength());
        Assert.Equal(10, full.GetProperty("recentRuns").GetArrayLength());
        var newest = full.GetProperty("recentActivity")[0];
        Assert.Equal("company.create", newest.GetProperty("action").GetString());
        Assert.Equal("Owner", newest.GetProperty("actor").GetString());
        Assert.Equal(8, full.GetProperty("companies").GetProperty("active").GetInt32());
        Assert.Equal(10, full.GetProperty("recentAlerts").GetArrayLength()); // newest 10 of the period
        Assert.Equal("Alert 0", full.GetProperty("recentAlerts")[0].GetProperty("subject").GetString());
    }

    [Fact]
    public async Task The_public_health_check_also_checks_the_database()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var response = await api.CreateClient().GetAsync("/api/health");
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("healthy", (await Json(response)).GetProperty("status").GetString());

        await using var broken = new ApiFactory("Host=127.0.0.1;Port=1;Database=none;Username=x;Password=x;Timeout=2");
        var down = await broken.CreateClient().GetAsync("/api/health");
        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, down.StatusCode);
    }
}
