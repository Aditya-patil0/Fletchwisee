using System.Net;
using System.Net.Http.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class BrevoWebhookEndpointTests(PostgresFixture pg)
{
    private const string Key = "a-webhook-key-for-tests";
    private const string Url = $"/api/webhooks/brevo?key={Key}";

    /// <summary>The API with the webhook switched on, and a user with one sent email.</summary>
    private async Task<(WebApplicationFactoryWithKey Api, Guid UserId, long DeliveryId)> SetUpAsync(string? key = Key)
    {
        var api = new WebApplicationFactoryWithKey(await pg.CreateDatabaseAsync(), key);
        await using var db = api.NewContext();
        var user = new User { GoogleSub = "sub-ravi", Email = "ravi@example.com", OnboardingCompleted = true };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var delivery = new EmailDelivery
        {
            UserId = user.Id, SlotType = "morning", LocalDate = new DateOnly(2026, 12, 12), PlanCode = "free",
            Status = "sent", JobCount = 4, ProviderMessageId = "abc123@example.com", SentAt = DateTimeOffset.UtcNow,
        };
        db.EmailDeliveries.Add(delivery);
        await db.SaveChangesAsync();
        return (api, user.Id, delivery.Id);
    }

    private static object Event(string kind, string messageId = "<abc123@example.com>", string email = "ravi@example.com") =>
        new Dictionary<string, object> { ["event"] = kind, ["email"] = email, ["message-id"] = messageId, ["ts"] = 1765530000 };

    private static async Task<(string Status, DateTimeOffset? UnsubscribedAt)> StateAsync(ApiFactory api)
    {
        await using var db = api.NewContext();
        return (await db.EmailDeliveries.Select(d => d.Status).SingleAsync(),
            await db.Users.Select(u => u.UnsubscribedAt).SingleAsync());
    }

    [Fact]
    public async Task A_hard_bounce_marks_the_email_bounced_but_keeps_the_user_subscribed()
    {
        var (api, _, _) = await SetUpAsync();
        await using var _api = api;

        var response = await api.CreateClient().PostAsJsonAsync(Url, Event("hard_bounce"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(("bounced", (DateTimeOffset?)null), await StateAsync(api));
    }

    [Theory]
    [InlineData("hard_bounce", false)]
    [InlineData("invalid_email", false)]
    [InlineData("blocked", true)] // can be a problem on our side
    public async Task A_dead_address_pauses_the_alerts_until_the_user_switches_them_on(string kind, bool stillOn)
    {
        var (api, _, _) = await SetUpAsync();
        await using var _api = api;
        async Task<bool> AlertsOnAsync() { await using var db = api.NewContext(); return (await db.Users.SingleAsync()).AlertsEnabled; }

        await api.CreateClient().PostAsJsonAsync(Url, Event(kind));
        Assert.Equal(stillOn, await AlertsOnAsync());

        // The user switches them on; Brevo sending the same event again does not undo that.
        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.AlertsEnabled, true));
        await api.CreateClient().PostAsJsonAsync(Url, Event(kind));
        Assert.True(await AlertsOnAsync());
    }

    [Fact]
    public async Task A_spam_complaint_marks_the_email_and_unsubscribes_the_user()
    {
        var (api, _, _) = await SetUpAsync();
        await using var _api = api;

        await api.CreateClient().PostAsJsonAsync(Url, Event("spam"));

        var (status, unsubscribedAt) = await StateAsync(api);
        Assert.Equal("complained", status);
        Assert.NotNull(unsubscribedAt);
        // The same event again changes nothing.
        await api.CreateClient().PostAsJsonAsync(Url, Event("spam"));
        Assert.Equal((status, unsubscribedAt), await StateAsync(api));
    }

    [Fact]
    public async Task An_unsubscribe_or_a_complaint_for_an_unknown_email_still_unsubscribes_by_address()
    {
        var (api, _, _) = await SetUpAsync();
        await using var _api = api;

        await api.CreateClient().PostAsJsonAsync(Url, new[] { Event("unsubscribed", messageId: "<other@x>", email: "RAVI@example.com") });

        var (status, unsubscribedAt) = await StateAsync(api);
        Assert.Equal("sent", status);
        Assert.NotNull(unsubscribedAt);
    }

    [Theory]
    [InlineData("delivered")]
    [InlineData("opened")]
    [InlineData("soft_bounce")]
    [InlineData("click")]
    public async Task Other_events_change_nothing(string kind)
    {
        var (api, _, _) = await SetUpAsync();
        await using var _api = api;

        Assert.Equal(HttpStatusCode.NoContent, (await api.CreateClient().PostAsJsonAsync(Url, Event(kind))).StatusCode);
        Assert.Equal(("sent", (DateTimeOffset?)null), await StateAsync(api));
    }

    [Fact]
    public async Task Callers_without_the_key_are_refused_and_without_a_key_the_webhook_is_off()
    {
        var (api, _, _) = await SetUpAsync();
        await using (api)
        {
            var client = api.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/webhooks/brevo?key=wrong", Event("spam"))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/webhooks/brevo", Event("spam"))).StatusCode);
            Assert.Equal(("sent", (DateTimeOffset?)null), await StateAsync(api));
        }

        var (off, _, _) = await SetUpAsync(key: null);
        await using (off)
            Assert.Equal(HttpStatusCode.NotFound, (await off.CreateClient().PostAsJsonAsync(Url, Event("spam"))).StatusCode);
    }

    [Fact]
    public async Task The_admin_settings_never_show_the_key()
    {
        var (api, _, _) = await SetUpAsync();
        await using var _api = api;
        var admin = await api.SignedInClientAsync("owner");

        var settings = await admin.GetStringAsync("/api/admin/settings");

        Assert.DoesNotContain(Key, settings);
        Assert.Contains("\"WebhookKey\":\"***\"", settings);
    }

    /// <summary>The test API with Email:WebhookKey set, or left empty for null.</summary>
    private sealed class WebApplicationFactoryWithKey(string connectionString, string? key) : ApiFactory(connectionString)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Email:WebhookKey", key ?? "");
        }
    }
}
