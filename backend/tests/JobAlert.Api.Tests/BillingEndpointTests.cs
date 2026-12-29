using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using JobAlert.Api.Billing;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Billing;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class BillingEndpointTests(PostgresFixture pg)
{
    private const short Free = 1, Pro = 2, Premium = 3;

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    /// <summary>A webhook as Razorpay sends it, signed with the secret.</summary>
    private static async Task<HttpResponseMessage> PostWebhookAsync(
        HttpClient client, string body, string? eventId, string secret = ApiFactory.WebhookSecret)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/razorpay/webhook")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Razorpay-Signature", BillingService.Sign(body, secret));
        if (eventId is not null) request.Headers.Add("X-Razorpay-Event-Id", eventId);
        return await client.SendAsync(request);
    }

    private static string Event(
        string name, string subscriptionId, string? userId, string planId = "plan_pro_test", long amount = 39900,
        string? email = "asha@example.com", string? paymentId = "pay_1", string status = "active", int days = 30)
    {
        var start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var end = DateTimeOffset.UtcNow.AddDays(days).ToUnixTimeSeconds();
        var payload = new Dictionary<string, object>
        {
            ["subscription"] = new
            {
                entity = new
                {
                    id = subscriptionId, plan_id = planId, status, current_start = start, current_end = end,
                    notes = userId is null ? new { } : (object)new { user_id = userId, plan_code = "pro" },
                },
            },
        };
        if (paymentId is not null)
            payload["payment"] = new { entity = new { id = paymentId, amount, currency = "INR", status = "captured", email, created_at = start } };
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["entity"] = "event", ["event"] = name, ["payload"] = payload });
    }

    private static async Task<Guid> SignInAsync(ApiFactory api, string account)
    {
        await api.SignedInClientAsync(account);
        await using var db = api.NewContext();
        return await db.Users.Where(u => u.Email == api.Accounts[account].Email).Select(u => u.Id).SingleAsync();
    }

    [Fact]
    public async Task Starting_a_payment_needs_a_session_and_names_the_user_in_the_subscription()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.CreateClient().PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);

        var client = await api.SignedInClientAsync("asha");
        var response = await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await Json(response);
        Assert.Equal("rzp_test_key", body.GetProperty("keyId").GetString());
        Assert.Equal("sub_test_1", body.GetProperty("subscriptionId").GetString());
        var created = Assert.Single(api.Payments.Created);
        Assert.Equal(("plan_pro_test", "pro"), (created.ProviderPlanId, created.PlanCode));
        await using var db = api.NewContext();
        Assert.Equal(await db.Users.Select(u => u.Id).SingleAsync(), created.UserId);
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync()); // nothing is paid yet
    }

    [Theory]
    [InlineData("free")]
    [InlineData("gold")]
    [InlineData(null)]
    public async Task A_plan_that_cannot_be_bought_is_refused(string? plan)
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan })).StatusCode);
        Assert.Empty(api.Payments.Created);
    }

    [Fact]
    public async Task A_plan_without_a_razorpay_plan_id_is_hidden_and_refused()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync())
            .WithWebHostBuilder(b => b.UseSetting("Razorpay:Plans:premium", ""));
        var client = api.CreateClient();
        await client.PostAsJsonAsync("/api/auth/google", new { credential = "asha" });

        var dashboard = await Json(await client.GetAsync("/api/dashboard"));
        Assert.Equal(["pro"], dashboard.GetProperty("billing").GetProperty("availablePlans").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "premium" })).StatusCode);
    }

    [Fact]
    public async Task A_yearly_plan_starts_with_its_own_razorpay_plan_and_only_where_one_is_set_up()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");

        var dashboard = await Json(await client.GetAsync("/api/dashboard"));
        var billing = dashboard.GetProperty("billing");
        Assert.Equal(["premium", "pro"], billing.GetProperty("availablePlans").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(["pro"], billing.GetProperty("availableYearlyPlans").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(10, billing.GetProperty("yearlyPriceMonths").GetInt32());

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "premium", period = "yearly" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro", period = "weekly" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro", period = "yearly" })).StatusCode);
        Assert.Equal(("plan_pro_yearly_test", "pro_yearly"), (api.Payments.Created.Single().ProviderPlanId, api.Payments.Created.Single().PlanCode));
    }

    [Fact]
    public async Task A_yearly_payment_of_ten_months_gives_the_plan_for_a_year()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(),
            Event("subscription.charged", "sub_1", id.ToString(), planId: "plan_pro_yearly_test", amount: 399000, days: 365), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Equal("captured", (await db.Payments.SingleAsync()).Status);
        var dashboard = await Json(await (await api.SignedInClientAsync("asha")).GetAsync("/api/dashboard"));
        Assert.Equal("yearly", dashboard.GetProperty("billing").GetProperty("subscription").GetProperty("period").GetString());
    }

    [Fact]
    public async Task A_yearly_plan_paid_at_the_monthly_price_gives_no_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(),
            Event("subscription.charged", "sub_1", id.ToString(), planId: "plan_pro_yearly_test", amount: 39900, days: 365), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Equal("review", (await db.Payments.SingleAsync()).Status);
    }

    [Fact]
    public async Task Razorpay_being_down_gives_a_clear_error()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");
        api.Payments.Fails = true;
        Assert.Equal(HttpStatusCode.BadGateway, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);
    }

    [Fact]
    public async Task A_webhook_with_a_wrong_or_missing_signature_changes_nothing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var body = Event("subscription.charged", "sub_1", id.ToString());

        var wrong = await PostWebhookAsync(api.CreateClient(), body, "evt_1", "another-secret");
        var missing = await api.CreateClient().PostAsync("/api/billing/razorpay/webhook", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Empty(db.Payments);
    }

    [Fact]
    public async Task A_payment_gives_the_plan_once_and_a_repeat_changes_nothing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        await using (var db = api.NewContext()) // a Pro plan allows three alert times; the user had picked all of them
        {
            db.NotificationSchedules.AddRange(
                new NotificationSchedule { UserId = id, SlotType = "morning", LocalTime = new TimeOnly(7, 30) });
            await db.SaveChangesAsync();
        }
        var body = Event("subscription.charged", "sub_1", id.ToString());

        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_1")).StatusCode);   // same event
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_2")).StatusCode);   // same payment, new event id

        await using var check = api.NewContext();
        Assert.Equal(Pro, await check.Users.Select(u => u.PlanId).SingleAsync());
        var subscription = await check.Subscriptions.SingleAsync();
        Assert.Equal(("sub_1", "active", Pro), (subscription.ProviderSubscriptionId, subscription.Status, subscription.PlanId));
        Assert.True(subscription.CurrentPeriodEnd > DateTimeOffset.UtcNow.AddDays(29));
        var payment = await check.Payments.SingleAsync();
        Assert.Equal((39900, "captured", id), (payment.AmountPaise, payment.Status, payment.UserId));
        Assert.Contains(await check.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == "billing.activate");

        var dashboard = await Json(await (await api.SignedInClientAsync("asha")).GetAsync("/api/dashboard"));
        Assert.Equal("pro", dashboard.GetProperty("user").GetProperty("plan").GetString());
        Assert.Equal("active", dashboard.GetProperty("billing").GetProperty("subscription").GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_payment_without_a_user_in_the_notes_is_matched_by_the_email()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", null, email: "Asha@Example.com"), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task A_payment_nobody_can_be_matched_to_is_kept_for_an_admin_and_gives_no_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", null, email: "stranger@example.com"), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        var payment = await db.Payments.SingleAsync();
        Assert.Equal(("review", null), (payment.Status, payment.UserId));
        Assert.Empty(db.Subscriptions);

        var admin = await api.SignedInClientAsync("owner");
        var health = await Json(await admin.GetAsync("/api/admin/health"));
        Assert.Contains(health.GetProperty("attention").EnumerateArray(), a => a.GetProperty("kind").GetString() == "payment-unmatched");
    }

    /// <summary>A payment from a Razorpay payment page: <c>payment.captured</c> with no subscription behind it.</summary>
    private static string PageEvent(string paymentId, long amount, string? email = "asha@example.com") =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["entity"] = "event", ["event"] = "payment.captured",
            ["payload"] = new
            {
                payment = new
                {
                    entity = new
                    {
                        id = paymentId, amount, currency = "INR", status = "captured", email,
                        created_at = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    },
                },
            },
        });

    [Fact]
    public async Task A_payment_page_payment_gives_the_plan_for_thirty_days_and_is_never_asked_of_razorpay()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        var body = PageEvent("pay_page1", 39900, "Asha@Example.com");
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_2")).StatusCode); // same payment again

        await using var db = api.NewContext();
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
        var subscription = await db.Subscriptions.SingleAsync();
        Assert.Equal(("cancelled", true, id), (subscription.Status, subscription.CancelAtPeriodEnd, subscription.UserId));
        Assert.InRange((subscription.CurrentPeriodEnd - subscription.CurrentPeriodStart).TotalDays, 29.99, 30.01);
        var payment = await db.Payments.SingleAsync();
        Assert.Equal(("captured", 39900, id), (payment.Status, payment.AmountPaise, payment.UserId));
        Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == "billing.activate");

        // The plan tab says it will not renew, and it ends by itself with the hourly job.
        var dashboard = await Json(await (await api.SignedInClientAsync("asha")).GetAsync("/api/dashboard"));
        Assert.Equal("pro", dashboard.GetProperty("user").GetProperty("plan").GetString());
        Assert.Equal("cancelled", dashboard.GetProperty("billing").GetProperty("subscription").GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_payment_page_payment_gives_the_plan_that_costs_that_amount()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PageEvent("pay_page1", 79900), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Premium, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task A_payment_page_payment_of_another_amount_or_from_another_email_is_kept_for_an_admin()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PageEvent("pay_odd", 12300), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PageEvent("pay_other", 39900, "someone.else@example.com"), "evt_2");

        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Empty(db.Subscriptions);
        Assert.All(await db.Payments.ToListAsync(), p => Assert.Equal("review", p.Status));
        Assert.Equal(2, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task Paying_again_on_a_payment_page_adds_another_month_after_the_first()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PageEvent("pay_1", 39900), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PageEvent("pay_2", 39900), "evt_2");

        await using var db = api.NewContext();
        var ends = await db.Subscriptions.OrderBy(s => s.CurrentPeriodEnd).Select(s => s.CurrentPeriodEnd).ToListAsync();
        Assert.Equal(2, ends.Count);
        Assert.InRange((ends[1] - ends[0]).TotalDays, 29.99, 30.01);
    }

    [Fact]
    public async Task A_payment_of_the_wrong_amount_gives_no_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString(), amount: 100), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Equal("review", (await db.Payments.SingleAsync()).Status);
    }

    [Fact]
    public async Task Premium_is_given_by_its_own_razorpay_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(),
            Event("subscription.charged", "sub_1", id.ToString(), planId: "plan_premium_test", amount: 79900), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Premium, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task Cancelling_keeps_the_plan_until_the_end_of_the_period()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var client = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/billing/cancel", null)).StatusCode);
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");

        var response = await client.PostAsync("/api/billing/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["sub_1"], api.Payments.Cancelled);
        var subscription = (await Json(response)).GetProperty("billing").GetProperty("subscription");
        Assert.True(subscription.GetProperty("cancelAtPeriodEnd").GetBoolean());
        Assert.Equal("pro", (await Json(response)).GetProperty("user").GetProperty("plan").GetString());
        // Buying again while the paid period runs is refused.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);
    }

    [Fact]
    public async Task Deleting_an_account_ends_its_paid_plan_at_razorpay_first()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var client = await api.SignedInClientAsync("asha");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");

        // Razorpay cannot be reached: nothing is deleted, and the user is told why.
        api.Payments.Fails = true;
        var refused = await client.DeleteAsync("/api/me");
        Assert.Equal(HttpStatusCode.BadGateway, refused.StatusCode);
        Assert.StartsWith("We could not cancel your paid plan", (await Json(refused)).GetProperty("title").GetString());
        await using (var db = api.NewContext())
            Assert.True(await db.Users.AnyAsync(u => u.Id == id));

        api.Payments.Fails = false;
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/me")).StatusCode);
        Assert.Equal(["sub_1"], api.Payments.EndedNow);
        await using (var db = api.NewContext())
            Assert.False(await db.Users.AnyAsync(u => u.Id == id));
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("completed")]
    [InlineData("expired")]
    public async Task Deleting_an_account_works_when_razorpay_already_ended_the_plan(string providerStatus)
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var client = await api.SignedInClientAsync("asha");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");

        // The webhook that ended it was lost, so our row still says active. Razorpay refuses to end it again.
        api.Payments.StatusWhenEndingRefused = providerStatus;
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/me")).StatusCode);
        await using var db = api.NewContext();
        Assert.False(await db.Users.AnyAsync(u => u.Id == id));
    }

    [Fact]
    public async Task Deleting_an_account_is_still_refused_when_razorpay_says_the_plan_runs()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var client = await api.SignedInClientAsync("asha");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");

        // Ending it failed and it is still active there, so it could still be charged: nothing is deleted.
        api.Payments.StatusWhenEndingRefused = "active";
        Assert.Equal(HttpStatusCode.BadGateway, (await client.DeleteAsync("/api/me")).StatusCode);
        await using var db = api.NewContext();
        Assert.True(await db.Users.AnyAsync(u => u.Id == id));
    }

    [Fact]
    public async Task Deleting_an_account_without_a_paid_plan_does_not_call_razorpay()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        api.Payments.Fails = true; // would refuse if it were called
        Assert.Equal(HttpStatusCode.NoContent, (await (await api.SignedInClientAsync("asha")).DeleteAsync("/api/me")).StatusCode);
        Assert.Empty(api.Payments.EndedNow);
    }

    [Fact]
    public async Task A_failed_renewal_is_marked_and_the_plan_ends_after_the_grace_period()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");

        await PostWebhookAsync(api.CreateClient(), Event("subscription.halted", "sub_1", id.ToString(), paymentId: null, status: "halted"), "evt_2");
        await using (var db = api.NewContext())
        {
            Assert.Equal("past_due", (await db.Subscriptions.SingleAsync()).Status);
            Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync()); // still paid for
            await db.Subscriptions.ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentPeriodEnd, DateTimeOffset.UtcNow.AddDays(-3)));
        }

        await using var scope = api.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<SubscriptionExpiry>().RunAsync(CancellationToken.None));

        await using var check = api.NewContext();
        Assert.Equal(Free, await check.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Equal("expired", (await check.Subscriptions.SingleAsync()).Status);
    }

    /// <summary>Signs asha in with a Pro plan whose renewal failed, its period having ended some time ago.</summary>
    private static async Task<HttpClient> UnpaidRenewalAsync(ApiFactory api, TimeSpan overdue)
    {
        var id = await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.pending", "sub_1", id.ToString(), paymentId: null, status: "pending"), "evt_2");
        await using var db = api.NewContext();
        await db.Subscriptions.ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentPeriodEnd, DateTimeOffset.UtcNow - overdue));
        return await api.SignedInClientAsync("asha");
    }

    private static async Task<int> ExpireAsync(ApiFactory api)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SubscriptionExpiry>().RunAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Activated_and_charged_at_the_same_moment_keep_the_payment()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var client = api.CreateClient();

        for (var i = 0; i < 10; i++)
        {
            var responses = await Task.WhenAll(
                PostWebhookAsync(client, Event("subscription.activated", $"sub_{i}", id.ToString(), paymentId: null), $"evt_a{i}"),
                PostWebhookAsync(client, Event("subscription.charged", $"sub_{i}", id.ToString(), paymentId: $"pay_{i}"), $"evt_c{i}"));
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        }

        await using var db = api.NewContext();
        Assert.Equal(10, await db.Subscriptions.CountAsync());
        Assert.Equal(10, await db.Payments.CountAsync(p => p.SubscriptionId != null && p.Status == "captured"));
        Assert.Equal(20, await db.WebhookEvents.CountAsync());
    }

    [Fact]
    public async Task While_a_renewal_is_unpaid_the_plan_can_be_cancelled_and_only_then_bought_again()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await UnpaidRenewalAsync(api, TimeSpan.FromHours(5));

        var shown = (await Json(await client.GetAsync("/api/dashboard"))).GetProperty("billing").GetProperty("subscription");
        Assert.Equal("past_due", shown.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);

        // Razorpay cannot be reached: it could still charge, so nothing changes.
        api.Payments.Fails = true;
        Assert.Equal(HttpStatusCode.BadGateway, (await client.PostAsync("/api/billing/cancel", null)).StatusCode);
        api.Payments.Fails = false;

        var cancelled = await Json(await client.PostAsync("/api/billing/cancel", null));
        Assert.Equal(["sub_1"], api.Payments.EndedNow);
        Assert.Equal(JsonValueKind.Null, cancelled.GetProperty("billing").GetProperty("subscription").ValueKind);
        Assert.Equal("free", cancelled.GetProperty("user").GetProperty("plan").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);
    }

    private static async Task<string?> SubscribeAsync(HttpClient client, string plan)
    {
        var response = await client.PostAsJsonAsync("/api/billing/subscribe", new { plan });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await Json(response)).GetProperty("subscriptionId").GetString();
    }

    [Fact]
    public async Task Two_tabs_pay_for_the_same_subscription_and_another_plan_ends_the_first()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");

        Assert.Equal("sub_test_1", await SubscribeAsync(client, "pro"));
        Assert.Equal("sub_test_1", await SubscribeAsync(client, "pro"));
        Assert.Empty(api.Payments.EndedNow);

        Assert.Equal("sub_test_2", await SubscribeAsync(client, "premium"));
        Assert.Equal(["sub_test_1"], api.Payments.EndedNow); // the Pro tab can no longer pay
        Assert.Equal("sub_test_2", await SubscribeAsync(client, "premium"));
    }

    [Fact]
    public async Task Two_tabs_at_the_same_moment_get_the_same_subscription()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        for (var i = 0; i < 5; i++)
        {
            api.Accounts[$"user{i}"] = new($"sub-user{i}", $"user{i}@example.com", "User", null);
            var client = await api.SignedInClientAsync($"user{i}");
            var ids = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SubscribeAsync(client, "pro")));
            Assert.Single(ids.Distinct());
        }
    }

    [Fact]
    public async Task A_payment_that_is_still_being_confirmed_cannot_be_made_twice()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var client = await api.SignedInClientAsync("asha");
        var subscription = (await SubscribeAsync(client, "pro"))!;

        // Paid at Razorpay, but its webhook is not here yet.
        api.Payments.Statuses[subscription] = "active";
        foreach (var plan in new[] { "pro", "premium" })
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan })).StatusCode);
        Assert.Single(api.Payments.Created);
        Assert.Empty(api.Payments.EndedNow);

        // Later the plan is over, and the user buys again.
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", subscription, id.ToString()), "evt_1");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.cancelled", subscription, id.ToString(), paymentId: null), "evt_2");
        await using (var db = api.NewContext())
            await db.Subscriptions.ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentPeriodEnd, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Equal(1, await ExpireAsync(api));
        api.Payments.Statuses[subscription] = "cancelled";
        Assert.Equal("sub_test_2", await SubscribeAsync(client, "pro"));
    }

    [Fact]
    public async Task An_earlier_checkout_that_cannot_be_looked_up_stops_a_new_one_only_while_its_plan_is_sold()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");
        api.Payments.Statuses[(await SubscribeAsync(client, "pro"))!] = "unknown";
        Assert.Equal(HttpStatusCode.BadGateway, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);

        // It was made with the test keys, whose plans had other ids.
        await using (var db = api.NewContext())
            await db.BillingCheckouts.ExecuteUpdateAsync(s => s.SetProperty(c => c.ProviderPlanId, "plan_of_the_test_keys"));
        Assert.Equal("sub_test_2", await SubscribeAsync(client, "pro"));
    }

    [Fact]
    public async Task A_disabled_user_is_not_charged_again_and_keeps_what_was_paid_for()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        var other = await SignInAsync(api, "owner");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_2", other.ToString(), paymentId: "pay_2"), "evt_2");
        var admin = await api.SignedInClientAsync("owner");
        await api.UnlockAsync("owner", JobAlert.Core.Entities.OtpPurposes.UserDisable);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/admin/users/{id}", new { isActive = false })).StatusCode);

        // Razorpay cannot be reached: the next run tries again.
        api.Payments.Fails = true;
        Assert.Equal(0, await ExpireAsync(api));
        api.Payments.Fails = false;
        Assert.Equal(0, await ExpireAsync(api));
        Assert.Equal(0, await ExpireAsync(api));

        Assert.Equal(["sub_1"], api.Payments.Cancelled); // once, and not the plan of the active user
        await using var db = api.NewContext();
        var subscription = await db.Subscriptions.SingleAsync(s => s.UserId == id);
        Assert.Equal(("active", true), (subscription.Status, subscription.CancelAtPeriodEnd));
        Assert.Equal(Pro, await db.Users.Where(u => u.Id == id).Select(u => u.PlanId).SingleAsync());
        Assert.Null((await db.AuditLogs.SingleAsync(a => a.Action == "billing.cancel")).ActorUserId);
    }

    [Fact]
    public async Task An_unpaid_renewal_of_a_disabled_user_is_ended_at_once()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await UnpaidRenewalAsync(api, TimeSpan.FromHours(5));
        await using var db = api.NewContext();
        await db.Users.ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false));

        Assert.Equal(1, await ExpireAsync(api));

        Assert.Equal(["sub_1"], api.Payments.EndedNow);
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task An_unpaid_plan_is_ended_at_razorpay_before_it_expires()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await UnpaidRenewalAsync(api, TimeSpan.FromDays(3));

        // Razorpay cannot be reached: the plan waits for the next run.
        api.Payments.Fails = true;
        Assert.Equal(0, await ExpireAsync(api));
        api.Payments.Fails = false;
        Assert.Equal(1, await ExpireAsync(api));

        Assert.Equal(["sub_1"], api.Payments.EndedNow);
        // Nothing is left to end when the account is deleted.
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/me")).StatusCode);
        Assert.Equal(["sub_1"], api.Payments.EndedNow);
    }

    [Fact]
    public async Task An_unpaid_plan_ends_here_after_a_week_without_razorpay_and_is_ended_there_on_deletion()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await UnpaidRenewalAsync(api, TimeSpan.FromDays(8));
        api.Payments.Fails = true;
        Assert.Equal(1, await ExpireAsync(api));
        api.Payments.Fails = false;

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/me")).StatusCode);
        Assert.Equal(["sub_1"], api.Payments.EndedNow);
    }

    [Fact]
    public async Task A_renewal_whose_webhook_was_lost_keeps_the_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await UnpaidRenewalAsync(api, TimeSpan.FromDays(3));
        api.Payments.StatusWhenEndingRefused = "active";
        api.Payments.PeriodEnd = DateTimeOffset.UtcNow.AddDays(27);

        Assert.Equal(0, await ExpireAsync(api));

        Assert.Empty(api.Payments.EndedNow);
        await using var db = api.NewContext();
        var subscription = await db.Subscriptions.SingleAsync();
        Assert.Equal("active", subscription.Status);
        Assert.True(subscription.CurrentPeriodEnd > DateTimeOffset.UtcNow.AddDays(26));
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task A_cancelled_plan_ends_when_its_paid_period_does_and_not_before()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.charged", "sub_1", id.ToString()), "evt_1");
        await PostWebhookAsync(api.CreateClient(), Event("subscription.cancelled", "sub_1", id.ToString(), paymentId: null, status: "cancelled"), "evt_2");

        await using var scope = api.Services.CreateAsyncScope();
        var expiry = scope.ServiceProvider.GetRequiredService<SubscriptionExpiry>();
        Assert.Equal(0, await expiry.RunAsync(CancellationToken.None)); // paid until the end of the month
        await using (var db = api.NewContext())
        {
            Assert.Equal("cancelled", (await db.Subscriptions.SingleAsync()).Status);
            await db.Subscriptions.ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentPeriodEnd, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }
        Assert.Equal(1, await expiry.RunAsync(CancellationToken.None));
        await using var check = api.NewContext();
        Assert.Equal(Free, await check.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task An_admin_changing_the_plan_still_switches_off_the_extra_alert_times()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var userId = await SignInAsync(api, "asha");
        await using (var db = api.NewContext())
        {
            await db.Users.ExecuteUpdateAsync(u => u.SetProperty(x => x.PlanId, Pro));
            db.NotificationSchedules.AddRange(
                new NotificationSchedule { UserId = userId, SlotType = "morning", LocalTime = new TimeOnly(7, 30) },
                new NotificationSchedule { UserId = userId, SlotType = "evening", LocalTime = new TimeOnly(18, 30) });
            await db.SaveChangesAsync();
        }
        var admin = await api.SignedInClientAsync("owner");

        var response = await admin.PutAsJsonAsync($"/api/admin/users/{userId}", new { plan = "free" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var check = api.NewContext();
        Assert.Equal(["morning"], await check.NotificationSchedules.Where(s => s.IsEnabled).Select(s => s.SlotType).ToListAsync());
    }
}
