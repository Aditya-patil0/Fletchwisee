using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Fetch;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminActionsEndpointTests(PostgresFixture pg)
{
    /// <summary>
    /// The test API with what the workers add for a manual fetch, but no timers. Every slot time is 00:00, so every
    /// slot is already due today.
    /// </summary>
    private sealed class FetchingApi(string connectionString) : ApiFactory(connectionString)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => services
                .Configure<FetchOptions>(o => o.SlotTimes = ["00:00", "00:00", "00:00"])
                .AddScoped<FetchProcessor>()
                .AddSingleton<ManualFetch>());
        }
    }

    private static async Task<string?> TitleOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();

    [Fact]
    public async Task A_fetch_slot_runs_again_once_and_is_audited()
    {
        await using var api = new FetchingApi(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using (var db = api.NewContext())
        {
            db.Companies.Add(new Company { Name = "Stripe", AtsSlug = "stripe", CompanyTypeId = 2 });
            db.FetchRuns.Add(new FetchRun { SlotType = "morning", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-30), Status = "failed" });
            await db.SaveChangesAsync();
        }

        var response = await admin.PostAsJsonAsync("/api/admin/fetch-runs", new { slot = "morning" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await api.Services.GetRequiredService<ManualFetch>().Last;

        await using var check = api.NewContext();
        var run = await check.FetchRuns.OrderByDescending(r => r.Id).FirstAsync();
        Assert.Equal(("morning", "success", 3), (run.SlotType, run.Status, run.JobsSeen));
        Assert.Equal("fetch.run", (await check.AuditLogs.SingleAsync()).Action);

        var again = await admin.PostAsJsonAsync("/api/admin/fetch-runs", new { slot = "morning" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("The morning fetch already worked today.", await TitleOf(again));
    }

    [Fact]
    public async Task A_fetch_is_refused_while_another_runs_for_a_wrong_slot_and_without_workers()
    {
        await using (var api = new FetchingApi(await pg.CreateDatabaseAsync()))
        {
            var admin = await api.SignedInClientAsync("owner");
            await using (var db = api.NewContext())
            {
                db.FetchRuns.Add(new FetchRun { SlotType = "evening", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-2), Status = "running" });
                await db.SaveChangesAsync();
            }
            var busy = await admin.PostAsJsonAsync("/api/admin/fetch-runs", new { slot = "morning" });
            Assert.Equal(("A fetch is running now. Try again when it has finished.", HttpStatusCode.Conflict), (await TitleOf(busy), busy.StatusCode));
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/fetch-runs", new { slot = "night" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await (await api.SignedInClientAsync("asha")).PostAsJsonAsync("/api/admin/fetch-runs", new { slot = "morning" })).StatusCode);
        }

        await using var plain = new ApiFactory(await pg.CreateDatabaseAsync()); // Workers:Enabled is false here
        var off = await (await plain.SignedInClientAsync("owner")).PostAsJsonAsync("/api/admin/fetch-runs", new { slot = "morning" });
        Assert.Equal(HttpStatusCode.Conflict, off.StatusCode);
        Assert.StartsWith("The workers are switched off", await TitleOf(off));
    }

    /// <summary>A user with a morning alert, and a failed morning email of `daysAgo` days ago.</summary>
    private static async Task<(Guid User, long Email)> SeedFailedEmailAsync(
        ApiFactory api, int daysAgo, Action<User>? change = null, string slot = "morning", TimeOnly slotTime = default)
    {
        await using var db = api.NewContext();
        var user = new User { Id = Guid.NewGuid(), GoogleSub = "ravi", Email = "ravi@example.com", FullName = "Ravi Kumar", OnboardingCompleted = true };
        change?.Invoke(user);
        db.Users.Add(user);
        db.NotificationSchedules.Add(new NotificationSchedule { UserId = user.Id, SlotType = slot, LocalTime = slotTime });
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime)
            .AddDays(-daysAgo);
        var email = new EmailDelivery { UserId = user.Id, SlotType = slot, LocalDate = day, PlanCode = "free", Status = "failed", Error = "Mailbox full" };
        db.EmailDeliveries.Add(email);
        await db.SaveChangesAsync();
        return (user.Id, email.Id);
    }

    [Fact]
    public async Task A_failed_email_of_today_is_prepared_again()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (userId, emailId) = await SeedFailedEmailAsync(api, daysAgo: 0);

        var response = await admin.PostAsync($"/api/admin/emails/{emailId}/resend", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var check = api.NewContext();
        Assert.False(await check.EmailDeliveries.AnyAsync()); // today's failed one makes room for the new one
        var slot = await check.NotificationSchedules.SingleAsync(s => s.UserId == userId);
        Assert.Equal(("pending", (short)0), (slot.Status, slot.Attempts));
        Assert.True(slot.NextRunAt <= DateTimeOffset.UtcNow);
        var entry = await check.AuditLogs.SingleAsync();
        Assert.Equal(("email.resend", "user", userId.ToString()), (entry.Action, entry.EntityType, entry.EntityId));
    }

    [Theory]
    [InlineData("evening", "Ravi Kumar's evening email of today goes out at 23:59, and takes these jobs along if they are still new. Sending one now would replace it.")]
    [InlineData(NotificationSchedule.OnDemand, "This would use up Ravi Kumar's on-demand email of today. They can ask for a new one themselves.")]
    public async Task An_older_failed_email_does_not_take_the_place_of_todays(string slot, string reason)
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (userId, emailId) = await SeedFailedEmailAsync(api, daysAgo: 1, slot: slot, slotTime: new TimeOnly(23, 59));

        var response = await admin.PostAsync($"/api/admin/emails/{emailId}/resend", null);

        Assert.Equal((reason, HttpStatusCode.Conflict), (await TitleOf(response), response.StatusCode));
        await using var check = api.NewContext();
        Assert.Equal("idle", (await check.NotificationSchedules.SingleAsync(s => s.UserId == userId)).Status);
    }

    [Fact]
    public async Task An_older_failed_email_is_kept_and_refusals_give_the_reason()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (userId, emailId) = await SeedFailedEmailAsync(api, daysAgo: 1);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/admin/emails/{emailId}/resend", null)).StatusCode);
        await using (var db = api.NewContext())
        {
            Assert.True(await db.EmailDeliveries.AnyAsync(e => e.Id == emailId)); // yesterday's stays in the history
            // Today's email now exists, so a second try is refused.
            db.EmailDeliveries.Add(new EmailDelivery
            {
                UserId = userId, SlotType = "morning", PlanCode = "free", Status = "sent",
                LocalDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime),
            });
            await db.NotificationSchedules.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "idle"));
            await db.SaveChangesAsync();
        }
        var twice = await admin.PostAsync($"/api/admin/emails/{emailId}/resend", null);
        Assert.Equal(("Ravi Kumar already has today's morning email. The jobs go out in the next one.", HttpStatusCode.Conflict),
            (await TitleOf(twice), twice.StatusCode));

        await using (var db = api.NewContext())
            await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.UnsubscribedAt, DateTimeOffset.UtcNow));
        Assert.Equal("Ravi Kumar unsubscribed, so gets no emails.", await TitleOf(await admin.PostAsync($"/api/admin/emails/{emailId}/resend", null)));

        await using var last = api.NewContext();
        var sentId = await last.EmailDeliveries.Where(e => e.Status == "sent").Select(e => e.Id).SingleAsync();
        Assert.Equal("Only a failed email can be sent again.", await TitleOf(await admin.PostAsync($"/api/admin/emails/{sentId}/resend", null)));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/admin/emails/999999/resend", null)).StatusCode);
    }
}
