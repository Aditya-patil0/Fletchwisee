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

/// <summary>Payments come from Razorpay payment pages and links. Razorpay's webhook is the only thing that changes a plan.</summary>
[Collection(PostgresCollection.Name)]
public class BillingEndpointTests(PostgresFixture pg)
{
    private const short Free = 1, Pro = 2, Premium = 3;

    private static readonly DateTimeOffset Base = new(2027, 1, 2, 10, 0, 0, TimeSpan.Zero);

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
        request.Headers.Add("X-Razorpay-Signature", RazorpayWebhook.Sign(body, secret));
        if (eventId is not null) request.Headers.Add("X-Razorpay-Event-Id", eventId);
        return await client.SendAsync(request);
    }

    /// <summary>A payment event: <c>payment.captured</c> or <c>payment.failed</c>. <paramref name="at"/> is when Razorpay says it happened.</summary>
    private static string PaymentEvent(
        string name, string paymentId, long amount = 39900, string? email = "asha@example.com", DateTimeOffset? at = null,
        string? errorDescription = null)
    {
        var time = (at ?? Base).ToUnixTimeSeconds();
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["entity"] = "event", ["event"] = name, ["created_at"] = time,
            ["payload"] = new
            {
                payment = new
                {
                    entity = new
                    {
                        id = paymentId, amount, currency = "INR", status = name == "payment.failed" ? "failed" : "captured", email,
                        created_at = time, error_code = errorDescription is null ? null : "BAD_REQUEST_ERROR",
                        error_description = errorDescription, error_reason = errorDescription is null ? null : "payment_failed",
                    },
                },
            },
        });
    }

    private static string RefundEvent(
        string name, string refundId, string paymentId, long amount = 39900, DateTimeOffset? at = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["entity"] = "event", ["event"] = name, ["created_at"] = (at ?? Base).ToUnixTimeSeconds(),
            ["payload"] = new
            {
                refund = new
                {
                    entity = new
                    {
                        id = refundId, payment_id = paymentId, amount, currency = "INR",
                        status = name == "refund.processed" ? "processed" : "pending", speed_processed = "normal",
                    },
                },
            },
        });

    private static async Task<Guid> SignInAsync(ApiFactory api, string account)
    {
        await api.SignedInClientAsync(account);
        await using var db = api.NewContext();
        return await db.Users.Where(u => u.Email == api.Accounts[account].Email).Select(u => u.Id).SingleAsync();
    }

    [Fact]
    public async Task There_are_no_endpoints_to_start_or_cancel_a_subscription()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");

        Assert.NotEqual(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/billing/subscribe", new { plan = "pro" })).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await client.PostAsync("/api/billing/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task A_webhook_with_a_wrong_or_missing_signature_changes_nothing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        var body = PaymentEvent("payment.captured", "pay_1");

        var wrong = await PostWebhookAsync(api.CreateClient(), body, "evt_1", "another-secret");
        var missing = await api.CreateClient().PostAsync("/api/billing/razorpay/webhook", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Empty(db.Payments);
        Assert.Empty(db.WebhookEvents); // an event nobody signed is not even remembered
    }

    [Fact]
    public async Task A_payment_gives_the_plan_for_thirty_days_and_never_renews()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_page1", email: "Asha@Example.com"), "evt_1")).StatusCode);

        await using var db = api.NewContext();
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
        var subscription = await db.Subscriptions.SingleAsync();
        Assert.Equal(("cancelled", true, id, "page_pay_page1"), (subscription.Status, subscription.CancelAtPeriodEnd, subscription.UserId, subscription.ProviderSubscriptionId));
        Assert.InRange((subscription.CurrentPeriodEnd - subscription.CurrentPeriodStart).TotalDays, 29.99, 30.01);
        var payment = await db.Payments.SingleAsync();
        Assert.Equal(("captured", 39900, id), (payment.Status, payment.AmountPaise, payment.UserId));
        Assert.Equal(Base, payment.LastEventAt);
        Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == "billing.activate");

        // The plan tab says it will not renew.
        var dashboard = await Json(await (await api.SignedInClientAsync("asha")).GetAsync("/api/dashboard"));
        Assert.Equal("pro", dashboard.GetProperty("user").GetProperty("plan").GetString());
        var billing = dashboard.GetProperty("billing");
        Assert.Equal("cancelled", billing.GetProperty("subscription").GetProperty("status").GetString());
        Assert.False(billing.TryGetProperty("availablePlans", out _));
    }

    [Fact]
    public async Task A_payment_gives_the_plan_that_costs_that_amount()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1", 79900), "evt_1");

        await using var db = api.NewContext();
        Assert.Equal(Premium, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task A_payment_of_another_amount_or_from_another_email_is_kept_for_an_admin()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_odd", 12300), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_other", email: "someone.else@example.com"), "evt_2");

        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Empty(db.Subscriptions);
        Assert.All(await db.Payments.ToListAsync(), p => Assert.Equal("review", p.Status));
        Assert.Equal(2, await db.Payments.CountAsync());

        var admin = await api.SignedInClientAsync("owner");
        var health = await Json(await admin.GetAsync("/api/admin/health"));
        Assert.Contains(health.GetProperty("attention").EnumerateArray(), a => a.GetProperty("kind").GetString() == "payment-unmatched");
    }

    [Fact]
    public async Task Paying_again_adds_another_month_after_the_first()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        var now = DateTimeOffset.UtcNow;

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1", at: now), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_2", at: now), "evt_2");

        await using var db = api.NewContext();
        var ends = await db.Subscriptions.OrderBy(s => s.CurrentPeriodEnd).Select(s => s.CurrentPeriodEnd).ToListAsync();
        Assert.Equal(2, ends.Count);
        Assert.InRange((ends[1] - ends[0]).TotalDays, 29.99, 30.01);
    }

    // Idempotency and order

    [Fact]
    public async Task The_same_event_is_applied_once_and_every_event_is_kept()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        var body = PaymentEvent("payment.captured", "pay_1");

        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_1")).StatusCode); // same event again
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_2")).StatusCode); // same payment, new event id

        await using var db = api.NewContext();
        Assert.Equal(1, await db.Payments.CountAsync());
        Assert.Equal(1, await db.Subscriptions.CountAsync());
        var events = await db.WebhookEvents.OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(["evt_1", "evt_2"], events.Select(e => e.Id));
        Assert.Equal((WebhookEventStatus.Processed, "payment.captured", "pay_1", (short)1), (events[0].Status, events[0].EventType, events[0].PaymentId, events[0].Attempts));
        Assert.Equal(WebhookEventStatus.Ignored, events[1].Status); // the payment was stored already
        Assert.Contains("already stored", events[1].Note);
    }

    [Fact]
    public async Task An_event_without_an_id_header_is_told_apart_by_its_body()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        var body = PaymentEvent("payment.captured", "pay_1");

        await PostWebhookAsync(api.CreateClient(), body, null);
        await PostWebhookAsync(api.CreateClient(), body, null);

        await using var db = api.NewContext();
        var stored = await db.WebhookEvents.SingleAsync();
        Assert.StartsWith("body-", stored.Id);
        Assert.Equal(1, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task Events_nobody_uses_are_kept_as_ignored()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.authorized", "pay_1"), "evt_1");

        await using var db = api.NewContext();
        var stored = await db.WebhookEvents.SingleAsync();
        Assert.Equal((WebhookEventStatus.Ignored, "payment.authorized"), (stored.Status, stored.EventType));
        Assert.Empty(db.Payments);
    }

    [Fact]
    public async Task An_event_that_fails_is_marked_failed_and_applied_when_razorpay_sends_it_again()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        var body = PaymentEvent("payment.captured", "pay_1");
        await using (var db = api.NewContext()) // a plan whose price matches, but no row can be saved: the payment id is taken by a bad row
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE payments ADD CONSTRAINT ck_test_block CHECK (provider_payment_id <> 'pay_1')");
        }

        var failed = await PostWebhookAsync(api.CreateClient(), body, "evt_1");

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await using (var db = api.NewContext())
        {
            var stored = await db.WebhookEvents.SingleAsync();
            Assert.Equal(WebhookEventStatus.Failed, stored.Status);
            Assert.NotNull(stored.Note);
            Assert.Empty(db.Payments);
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE payments DROP CONSTRAINT ck_test_block");
        }

        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), body, "evt_1")).StatusCode);

        await using var check = api.NewContext();
        var again = await check.WebhookEvents.SingleAsync();
        Assert.Equal((WebhookEventStatus.Processed, (short)2), (again.Status, again.Attempts));
        Assert.Equal(Pro, await check.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task An_event_another_request_is_applying_is_not_applied_twice_and_is_sent_again_later()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        await using (var db = api.NewContext())
            db.WebhookEvents.Add(new WebhookEvent { Id = "evt_1", ReceivedAt = DateTimeOffset.UtcNow, Status = WebhookEventStatus.Received, Attempts = 1 });
        await using (var db = api.NewContext())
        {
            db.WebhookEvents.Add(new WebhookEvent { Id = "evt_1", ReceivedAt = DateTimeOffset.UtcNow, Status = WebhookEventStatus.Received, Attempts = 1 });
            await db.SaveChangesAsync();
        }

        var busy = await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_1");

        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        await using var check = api.NewContext();
        Assert.Empty(check.Payments);

        // One that stayed "received" for minutes was interrupted, and is taken again.
        await check.WebhookEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReceivedAt, DateTimeOffset.UtcNow.AddMinutes(-5)));
        Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_1")).StatusCode);
        Assert.Equal(Pro, await check.Users.Select(u => u.PlanId).SingleAsync());
    }

    [Fact]
    public async Task Two_copies_of_an_event_at_the_same_moment_give_one_payment()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        var body = PaymentEvent("payment.captured", "pay_1");

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostWebhookAsync(api.CreateClient(), body, "evt_1")));

        Assert.All(answers, a => Assert.Contains(a.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        await using var db = api.NewContext();
        Assert.Equal(1, await db.Payments.CountAsync());
        Assert.Equal(1, await db.Subscriptions.CountAsync());
        Assert.Equal(WebhookEventStatus.Processed, (await db.WebhookEvents.SingleAsync()).Status);
    }

    // Failed payments

    [Fact]
    public async Task A_failed_payment_is_stored_with_its_reason_and_changes_nothing_else()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var id = await SignInAsync(api, "asha");

        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.failed", "pay_bad", errorDescription: "Your bank declined the payment"), "evt_1")).StatusCode);

        await using var db = api.NewContext();
        Assert.Equal(Free, await db.Users.Select(u => u.PlanId).SingleAsync()); // still where they were
        Assert.Empty(db.Subscriptions);
        var payment = await db.Payments.SingleAsync();
        Assert.Equal((PaymentStatus.Failed, id, "BAD_REQUEST_ERROR", "Your bank declined the payment"),
            (payment.Status, payment.UserId, payment.FailureCode, payment.FailureReason));
        Assert.Equal(Base, payment.FailedAt);
        Assert.Null(payment.FailureNoticeSentAt); // the email is sent by the worker
        var audit = await db.AuditLogs.SingleAsync(a => a.Action == "billing.payment-failed");
        Assert.Equal(("user", id.ToString()), (audit.EntityType, audit.EntityId));
        Assert.Equal((WebhookEventStatus.Processed, "payment.failed"), ((await db.WebhookEvents.SingleAsync()).Status, "payment.failed"));
    }

    [Fact]
    public async Task A_failed_payment_does_not_end_a_plan_that_is_running()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_ok"), "evt_1");

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.failed", "pay_bad", errorDescription: "Card expired"), "evt_2");

        await using var db = api.NewContext();
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Equal(["captured", "failed"], await db.Payments.OrderBy(p => p.Status).Select(p => p.Status).ToListAsync());
    }

    [Fact]
    public async Task A_failed_payment_nobody_can_be_matched_to_is_stored_without_a_user()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.failed", "pay_bad", email: "stranger@example.com", errorDescription: "Declined"), "evt_1");

        await using var db = api.NewContext();
        var payment = await db.Payments.SingleAsync();
        Assert.Equal((PaymentStatus.Failed, null), (payment.Status, payment.UserId));
        Assert.Equal("stranger@example.com", payment.Email);
        Assert.Equal("payment", (await db.AuditLogs.SingleAsync(a => a.Action == "billing.payment-failed")).EntityType);
    }

    [Fact]
    public async Task A_failure_that_arrives_after_its_capture_never_lowers_the_payment()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1", at: Base.AddMinutes(2)), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.failed", "pay_1", at: Base, errorDescription: "Declined"), "evt_2");

        await using var db = api.NewContext();
        Assert.Equal(PaymentStatus.Captured, (await db.Payments.SingleAsync()).Status);
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
        Assert.Equal(WebhookEventStatus.Ignored, (await db.WebhookEvents.SingleAsync(e => e.Id == "evt_2")).Status);
    }

    [Fact]
    public async Task A_capture_that_arrives_after_a_failure_of_the_same_payment_still_gives_the_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.failed", "pay_1", at: Base.AddMinutes(-1), errorDescription: "Declined"), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1", at: Base), "evt_2");

        await using var db = api.NewContext();
        var payment = await db.Payments.SingleAsync();
        Assert.Equal((PaymentStatus.Captured, Base), (payment.Status, payment.LastEventAt));
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync());
    }

    // Refunds (recorded, no plan change yet)

    [Fact]
    public async Task A_refund_is_stored_and_marks_the_payment_refunded_without_touching_the_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_1");

        await PostWebhookAsync(api.CreateClient(), RefundEvent("refund.created", "rfnd_1", "pay_1", at: Base.AddMinutes(1)), "evt_2");
        await PostWebhookAsync(api.CreateClient(), RefundEvent("refund.processed", "rfnd_1", "pay_1", at: Base.AddMinutes(2)), "evt_3");

        await using var db = api.NewContext();
        var refund = await db.PaymentRefunds.SingleAsync();
        Assert.Equal((RefundStatus.Processed, 39900, "normal"), (refund.Status, refund.AmountPaise, refund.Speed));
        var payment = await db.Payments.SingleAsync();
        Assert.Equal((PaymentStatus.Refunded, payment.Id), (payment.Status, refund.PaymentId));
        Assert.Equal(Pro, await db.Users.Select(u => u.PlanId).SingleAsync()); // what to do with the plan is decided later
        Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == "billing.refund");
    }

    [Fact]
    public async Task A_part_refund_marks_the_payment_partially_refunded()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_1");

        await PostWebhookAsync(api.CreateClient(), RefundEvent("refund.processed", "rfnd_1", "pay_1", amount: 10000, at: Base.AddMinutes(1)), "evt_2");

        await using var db = api.NewContext();
        Assert.Equal(PaymentStatus.PartiallyRefunded, (await db.Payments.SingleAsync()).Status);
    }

    [Fact]
    public async Task An_older_refund_event_never_undoes_a_newer_one()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_1");

        await PostWebhookAsync(api.CreateClient(), RefundEvent("refund.processed", "rfnd_1", "pay_1", at: Base.AddMinutes(2)), "evt_2");
        await PostWebhookAsync(api.CreateClient(), RefundEvent("refund.created", "rfnd_1", "pay_1", at: Base.AddMinutes(1)), "evt_3"); // late

        await using var db = api.NewContext();
        Assert.Equal(RefundStatus.Processed, (await db.PaymentRefunds.SingleAsync()).Status);
        Assert.Equal(WebhookEventStatus.Ignored, (await db.WebhookEvents.SingleAsync(e => e.Id == "evt_3")).Status);
    }

    [Fact]
    public async Task A_refund_that_arrives_before_its_payment_is_linked_when_the_payment_comes()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");

        await PostWebhookAsync(api.CreateClient(), RefundEvent("refund.processed", "rfnd_1", "pay_1"), "evt_1");
        await using (var db = api.NewContext())
        {
            var early = await db.PaymentRefunds.SingleAsync();
            Assert.Null(early.PaymentId);
            Assert.Empty(db.Payments);
        }

        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_2");

        await using var check = api.NewContext();
        var payment = await check.Payments.SingleAsync();
        Assert.Equal(payment.Id, (await check.PaymentRefunds.SingleAsync()).PaymentId);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }

    // Other

    [Fact]
    public async Task A_cancelled_plan_ends_when_its_paid_period_does_and_not_before()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SignInAsync(api, "asha");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1", at: DateTimeOffset.UtcNow), "evt_1");

        await using var scope = api.Services.CreateAsyncScope();
        var expiry = scope.ServiceProvider.GetRequiredService<SubscriptionExpiry>();
        Assert.Equal(0, await expiry.RunAsync(CancellationToken.None)); // paid for 30 days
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
    public async Task Deleting_an_account_needs_nothing_from_razorpay_and_removes_its_payments()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var client = await api.SignedInClientAsync("asha");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.captured", "pay_1"), "evt_1");
        await PostWebhookAsync(api.CreateClient(), PaymentEvent("payment.failed", "pay_2", errorDescription: "Declined"), "evt_2");

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/me")).StatusCode);

        await using var db = api.NewContext();
        Assert.Empty(db.Users.Where(u => u.Email == "asha@example.com"));
        Assert.Empty(db.Payments);
        Assert.Empty(db.Subscriptions);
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
