using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminInsightsEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/insights";
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    /// <summary>A moment on a day in India, so the test does not depend on the time it runs.</summary>
    private static DateTimeOffset IndiaTime(int daysAgo, int hour)
    {
        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India).Date;
        var local = today.AddDays(-daysAgo).AddHours(hour);
        return new DateTimeOffset(local, India.GetUtcOffset(local)).ToUniversalTime(); // Npgsql writes UTC only
    }

    private static async Task SeedAsync(ApiFactory api, int jobsPerDay = 3)
    {
        await using var db = api.NewContext();
        var company = db.Companies.Add(new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2 }).Entity;
        var user = db.Users.Add(new User { Id = Guid.NewGuid(), GoogleSub = "x", Email = "ravi@example.com", OnboardingCompleted = true, CreatedAt = IndiaTime(1, 9) }).Entity;
        db.Users.Add(new User { GoogleSub = "y", Email = "new@example.com", CreatedAt = IndiaTime(0, 9) }); // still onboarding
        await db.SaveChangesAsync();

        var n = 0;
        foreach (var daysAgo in new[] { 0, 1 })
            for (var i = 0; i < jobsPerDay; i++)
            {
                var job = db.Jobs.Add(new Job
                {
                    CompanyId = company.Id, ExternalId = $"{daysAgo}-{i}", Title = "Backend Engineer", Url = "https://x/" + n++,
                    FirstSeenAt = IndiaTime(daysAgo, 6), LastSeenAt = DateTimeOffset.UtcNow,
                }).Entity;
                await db.SaveChangesAsync();
                if (i > 0) db.JobRoleMatches.Add(new JobRoleMatch { JobId = job.Id, RoleId = 1 }); // all but one match
            }

        // Two sent today (morning, evening), one sent yesterday morning, one bounced, one failed.
        db.EmailDeliveries.AddRange(
            Email(user.Id, "morning", 0, "sent", sentAfterSeconds: 60),
            Email(user.Id, "evening", 0, "sent", sentAfterSeconds: 120),
            Email(user.Id, "morning", 1, "bounced", sentAfterSeconds: 30),
            Email(user.Id, "afternoon", 1, "failed", sentAfterSeconds: null),
            Email(user.Id, "on_demand", 0, "sent", sentAfterSeconds: 70));
        db.FetchRuns.AddRange(
            new FetchRun { SlotType = "morning", StartedAt = IndiaTime(1, 6), Status = "failed" },
            new FetchRun { SlotType = "morning", StartedAt = IndiaTime(1, 6).AddMinutes(20), Status = "success" }, // the retry
            new FetchRun { SlotType = "evening", StartedAt = IndiaTime(0, 17), Status = "partial" });

        // Pro paid today and yesterday, and one payment was not applied to a plan. Only a plan that has not ended counts.
        db.Payments.AddRange(
            new Payment { Id = Guid.NewGuid(), UserId = user.Id, ProviderPaymentId = $"pay_{n}_1", AmountPaise = 39900, Status = "captured", PaidAt = IndiaTime(0, 10) },
            new Payment { Id = Guid.NewGuid(), UserId = user.Id, ProviderPaymentId = $"pay_{n}_2", AmountPaise = 39900, Status = "captured", PaidAt = IndiaTime(1, 10) },
            new Payment { Id = Guid.NewGuid(), ProviderPaymentId = $"pay_{n}_3", AmountPaise = 79900, Status = "review", PaidAt = IndiaTime(0, 11) });
        var now = DateTimeOffset.UtcNow;
        db.Subscriptions.AddRange(
            new Subscription { Id = Guid.NewGuid(), UserId = user.Id, PlanId = 2, Status = "cancelled", ProviderSubscriptionId = $"sub_{n}_1", CurrentPeriodStart = now.AddDays(-1), CurrentPeriodEnd = now.AddDays(29) },
            new Subscription { Id = Guid.NewGuid(), UserId = user.Id, PlanId = 2, Status = "expired", ProviderSubscriptionId = $"sub_{n}_2", CurrentPeriodStart = now.AddDays(-60), CurrentPeriodEnd = now.AddDays(-30) });
        await db.SaveChangesAsync();
    }

    private static EmailDelivery Email(Guid userId, string slot, int daysAgo, string status, int? sentAfterSeconds)
    {
        var queued = IndiaTime(daysAgo, slot == "morning" ? 7 : slot == "afternoon" ? 13 : slot == "on_demand" ? 11 : 18);
        return new EmailDelivery
        {
            UserId = userId, SlotType = slot, LocalDate = DateOnly.FromDateTime(queued.Date), PlanCode = "pro", Status = status,
            QueuedAt = queued, SentAt = sentAfterSeconds is { } s ? queued.AddSeconds(s) : null,
        };
    }

    [Fact]
    public async Task Counts_emails_jobs_runs_and_sign_ups_by_day_in_india()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner"); // signs up today too
        await SeedAsync(api);

        var insights = await admin.GetFromJsonAsync<JsonElement>($"{Url}?days=7");

        Assert.Equal(7, insights.GetProperty("period").GetInt32());
        var days = insights.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(7, days.Count);
        var (yesterday, today) = (days[5], days[6]);
        Assert.Equal((1, 0, 1, 3, 2), (today.GetProperty("sentMorning").GetInt32(), today.GetProperty("sentAfternoon").GetInt32(),
            today.GetProperty("sentEvening").GetInt32(), today.GetProperty("jobsNew").GetInt32(), today.GetProperty("jobsMatched").GetInt32()));
        Assert.Equal(1, yesterday.GetProperty("sentMorning").GetInt32()); // the bounced one was sent
        Assert.Equal(1, today.GetProperty("sentOnDemand").GetInt32()); // counted on its own, not as a time of day
        Assert.Equal(0, yesterday.GetProperty("sentOnDemand").GetInt32());
        Assert.Equal(0, days[0].GetProperty("jobsNew").GetInt32());

        var emails = insights.GetProperty("emails");
        Assert.Equal((4, 1, 1, 0, 70), (emails.GetProperty("sent").GetInt32(), emails.GetProperty("failed").GetInt32(),
            emails.GetProperty("bounced").GetInt32(), emails.GetProperty("complained").GetInt32(),
            emails.GetProperty("averageSendDelaySeconds").GetInt32()));

        var runs = insights.GetProperty("runs").EnumerateArray().Select(r => (r.GetProperty("slot").GetString(), r.GetProperty("status").GetString())).ToList();
        Assert.Equal([("morning", "success"), ("evening", "partial")], runs); // the retried slot shows how it ended

        Assert.Equal(("Backend Engineer", 4), (insights.GetProperty("topRoles")[0].GetProperty("name").GetString(), insights.GetProperty("topRoles")[0].GetProperty("count").GetInt32()));
        Assert.Equal(("Acme", 6), (insights.GetProperty("topCompanies")[0].GetProperty("name").GetString(), insights.GetProperty("topCompanies")[0].GetProperty("count").GetInt32()));
        Assert.Equal((3, 1), (insights.GetProperty("signedUp").GetInt32(), insights.GetProperty("onboarded").GetInt32()));
        Assert.Equal(3, days.Sum(d => d.GetProperty("signedUp").GetInt32())); // the same sign-ups, by day

        var revenue = insights.GetProperty("revenue");
        Assert.Equal((79800L, 2, 1, 1), (revenue.GetProperty("revenuePaise").GetInt64(), revenue.GetProperty("payments").GetInt32(),
            revenue.GetProperty("toReview").GetInt32(), revenue.GetProperty("paidUsers").GetInt32()));
        Assert.Equal((39900L, 39900L), (today.GetProperty("revenuePaise").GetInt64(), yesterday.GetProperty("revenuePaise").GetInt64()));
    }

    [Fact]
    public async Task Only_admins_see_it_and_the_period_is_kept_between_1_and_30_days()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await api.SignedInClientAsync("asha")).GetAsync(Url)).StatusCode);
        var admin = await api.SignedInClientAsync("owner");

        Assert.Equal(14, (await admin.GetFromJsonAsync<JsonElement>(Url)).GetProperty("days").GetArrayLength());
        Assert.Equal(30, (await admin.GetFromJsonAsync<JsonElement>($"{Url}?days=400")).GetProperty("days").GetArrayLength());
        Assert.Equal(1, (await admin.GetFromJsonAsync<JsonElement>($"{Url}?days=0")).GetProperty("days").GetArrayLength());
    }

    [Fact]
    public async Task Needs_the_same_queries_however_much_data_there_is()
    {
        var connectionString = await pg.CreateDatabaseAsync();
        await using var api = new ApiFactory(connectionString);
        var counter = new CommandCounter();
        await using var counted = api.Counting(connectionString, counter);
        var client = counted.CreateClient();
        await client.PostAsJsonAsync("/api/auth/google", new { credential = "owner" });

        counter.Count = 0;
        await client.GetAsync(Url);
        var empty = counter.Count;
        await SeedAsync(api, jobsPerDay: 40);
        counter.Count = 0;
        await client.GetAsync(Url);

        Assert.Equal(empty, counter.Count);
        Assert.Equal(9, counter.Count); // the session and eight queries
    }
}
