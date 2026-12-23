using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminPaymentsEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/payments";

    /// <summary>Ravi paid for Pro twice; a third payment came from an email no user has, so it waits for review.</summary>
    private static async Task SeedAsync(ApiFactory api, int extra = 0)
    {
        await using var db = api.NewContext();
        var now = DateTimeOffset.UtcNow;
        var user = db.Users.Add(new User { Id = Guid.NewGuid(), GoogleSub = "ravi", Email = "ravi@example.com", FullName = "Ravi Kumar" }).Entity;
        var subscription = db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(), UserId = user.Id, PlanId = 2, Status = "active", ProviderSubscriptionId = "sub_1",
            CurrentPeriodStart = now.AddDays(-1), CurrentPeriodEnd = now.AddDays(29),
        }).Entity;
        db.Payments.AddRange(
            new Payment { Id = Guid.NewGuid(), UserId = user.Id, SubscriptionId = subscription.Id, ProviderPaymentId = "pay_old", ProviderSubscriptionId = "sub_1", AmountPaise = 39900, Status = "captured", PaidAt = now.AddDays(-30) },
            new Payment { Id = Guid.NewGuid(), UserId = user.Id, SubscriptionId = subscription.Id, ProviderPaymentId = "pay_new", ProviderSubscriptionId = "sub_1", AmountPaise = 39900, Status = "captured", PaidAt = now.AddHours(-1) },
            new Payment { Id = Guid.NewGuid(), Email = "stranger@example.com", ProviderPaymentId = "pay_review", ProviderSubscriptionId = "sub_x", AmountPaise = 79900, Status = "review", PaidAt = now.AddDays(-2) });
        for (var i = 0; i < extra; i++)
            db.Payments.Add(new Payment { Id = Guid.NewGuid(), UserId = user.Id, SubscriptionId = subscription.Id, ProviderPaymentId = $"pay_{i}", AmountPaise = 39900, Status = "captured", PaidAt = now.AddDays(-40 - i) });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Lists_payments_newest_first_with_the_user_and_plan()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SeedAsync(api);
        var admin = await api.SignedInClientAsync("owner");

        var page = await admin.GetFromJsonAsync<JsonElement>(Url);
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        var items = page.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["pay_new", "pay_review", "pay_old"], items.Select(p => p.GetProperty("providerPaymentId").GetString()));

        var paid = items[0];
        Assert.Equal(("Ravi Kumar", "ravi@example.com", "pro", 39900, "captured"),
            (paid.GetProperty("user").GetString(), paid.GetProperty("email").GetString(), paid.GetProperty("plan").GetString(),
             paid.GetProperty("amountPaise").GetInt32(), paid.GetProperty("status").GetString()));

        // Not matched to a user: no user or plan, and the payer's email so an admin can find them.
        var review = items[1];
        Assert.Equal(JsonValueKind.Null, review.GetProperty("userId").ValueKind);
        Assert.Equal(JsonValueKind.Null, review.GetProperty("plan").ValueKind);
        Assert.Equal("stranger@example.com", review.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Filters_by_status_and_pages()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        await SeedAsync(api);
        var admin = await api.SignedInClientAsync("owner");

        var review = await admin.GetFromJsonAsync<JsonElement>($"{Url}?status=review");
        Assert.Equal(1, review.GetProperty("total").GetInt32());
        Assert.Equal("pay_review", review.GetProperty("items")[0].GetProperty("providerPaymentId").GetString());

        var second = await admin.GetFromJsonAsync<JsonElement>($"{Url}?status=captured&page=2&pageSize=1");
        Assert.Equal(2, second.GetProperty("total").GetInt32());
        Assert.Equal("pay_old", second.GetProperty("items")[0].GetProperty("providerPaymentId").GetString());
    }

    [Fact]
    public async Task Only_admins_see_payments()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await api.SignedInClientAsync("asha")).GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Needs_the_same_queries_however_many_payments_there_are()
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
        await SeedAsync(api, extra: 30);
        counter.Count = 0;
        await client.GetAsync(Url);

        Assert.Equal(empty, counter.Count);
        Assert.Equal(3, counter.Count); // the session, the count and the page
    }

    [Fact]
    public async Task Shows_where_each_payment_goes_for_every_plan_and_period()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var split = await admin.GetFromJsonAsync<JsonElement>($"{Url}/split");

        Assert.False(split.GetProperty("gstCharged").GetBoolean()); // no GSTIN in the tests
        Assert.Equal((400L, 10), (split.GetProperty("feePaise").GetInt64(), split.GetProperty("yearlyPriceMonths").GetInt32()));
        var rows = split.GetProperty("rows").EnumerateArray().Select(r => (
            r.GetProperty("plan").GetString(), r.GetProperty("period").GetString(), r.GetProperty("pricePaise").GetInt64(),
            r.GetProperty("taxablePaise").GetInt64(), r.GetProperty("cgstPaise").GetInt64(), r.GetProperty("sgstPaise").GetInt64(),
            r.GetProperty("keepPaise").GetInt64())).ToList();
        Assert.Equal(
            [("Pro", "monthly", 39900L, 33814L, 3043L, 3043L, 33414L), ("Premium", "monthly", 79900L, 67712L, 6094L, 6094L, 67312L),
             ("Pro", "yearly", 399000L, 338136L, 30432L, 30432L, 337736L), ("Premium", "yearly", 799000L, 677119L, 60941L, 60940L, 676719L)],
            rows);

        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"{Url}/split")).StatusCode);
    }
}
