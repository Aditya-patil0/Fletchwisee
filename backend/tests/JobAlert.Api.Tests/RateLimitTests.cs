using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.Hosting;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class RateLimitTests(PostgresFixture pg)
{
    /// <summary>The test API with small limits, so a test can reach them.</summary>
    private sealed class LimitedApi(string connectionString) : ApiFactory(connectionString)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("RateLimits:PerMinute", "8");
            builder.UseSetting("RateLimits:SignInPerMinute", "3");
            builder.UseSetting("RateLimits:SlugChecksPerMinute", "2");
            builder.UseSetting("RateLimits:SubscribesPerMinute", "2");
            builder.UseSetting("Email:WebhookKey", "key");
        }
    }

    [Fact]
    public async Task Each_user_has_their_own_limit_and_health_checks_have_none()
    {
        await using var api = new LimitedApi(await pg.CreateDatabaseAsync());
        var asha = await api.SignedInClientAsync("asha");
        var owner = await api.SignedInClientAsync("owner");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 9; i++) statuses.Add((await asha.GetAsync("/api/me")).StatusCode);

        Assert.Equal(8, statuses.Count(s => s == HttpStatusCode.OK));
        var refused = await asha.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("60", refused.Headers.RetryAfter?.ToString());
        Assert.StartsWith("Too many requests", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        // Another user is not affected, and health checks are never limited.
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/me")).StatusCode);
        for (var i = 0; i < 12; i++) Assert.Equal(HttpStatusCode.OK, (await asha.GetAsync("/api/health")).StatusCode);
    }

    [Fact]
    public async Task Sign_in_and_unsubscribe_have_a_tighter_limit_per_address()
    {
        await using var api = new LimitedApi(await pg.CreateDatabaseAsync());
        var client = api.CreateClient();

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync("/api/auth/google", new { credential = "not-a-known-token" })).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await client.PostAsJsonAsync("/api/auth/google", new { credential = "asha" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsync("/api/unsubscribe?token=x", null)).StatusCode);
    }

    [Fact]
    public async Task The_board_check_is_limited_and_the_webhook_is_not()
    {
        await using var api = new LimitedApi(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/admin/companies/check-slug", new { slug = "stripe" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await admin.PostAsJsonAsync("/api/admin/companies/check-slug", new { slug = "stripe" })).StatusCode);

        var webhook = api.CreateClient();
        for (var i = 0; i < 12; i++)
            Assert.Equal(HttpStatusCode.NoContent,
                (await webhook.PostAsJsonAsync("/api/webhooks/brevo?key=key", new { @event = "delivered" })).StatusCode);
    }

    [Fact]
    public async Task Starting_a_paid_plan_is_limited_and_the_razorpay_webhook_is_not()
    {
        await using var api = new LimitedApi(await pg.CreateDatabaseAsync());
        var user = await api.SignedInClientAsync("asha");

        // Every try counts, also one Razorpay never sees, so a script cannot work around the limit.
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/billing/subscribe", new { plan = "gold" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await user.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);

        // An unsigned call is refused by the webhook itself, never by the limiter.
        var webhook = api.CreateClient();
        for (var i = 0; i < 12; i++)
            Assert.Equal(HttpStatusCode.BadRequest,
                (await webhook.PostAsJsonAsync("/api/billing/razorpay/webhook", new { @event = "subscription.charged" })).StatusCode);
    }
}
