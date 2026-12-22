using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Infrastructure.Email;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class UnsubscribeEndpointTests(PostgresFixture pg)
{
    private static async Task<(ApiFactory Api, HttpClient Asha, Guid AshaId, string Token)> SetUpAsync(PostgresFixture pg)
    {
        var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var asha = await api.SignedInClientAsync("asha");
        await using var db = api.NewContext();
        var id = (await db.Users.SingleAsync()).Id;
        return (api, asha, id, api.Services.GetRequiredService<UnsubscribeLinks>().TokenFor(id));
    }

    private static async Task<DateTimeOffset?> UnsubscribedAtAsync(ApiFactory api)
    {
        await using var db = api.NewContext();
        return (await db.Users.SingleAsync()).UnsubscribedAt;
    }

    [Fact]
    public async Task A_mail_app_unsubscribes_with_one_click_and_no_session()
    {
        var (api, _, _, token) = await SetUpAsync(pg);
        await using var _api = api;
        // What Gmail sends for the List-Unsubscribe-Post header (RFC 8058).
        var oneClick = new FormUrlEncodedContent([new("List-Unsubscribe", "One-Click")]);

        var response = await api.CreateClient().PostAsync($"/api/unsubscribe?token={token}", oneClick);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var first = await UnsubscribedAtAsync(api);
        Assert.NotNull(first);
        // A second click changes nothing, also not the time.
        Assert.Equal(HttpStatusCode.NoContent, (await api.CreateClient().PostAsync($"/api/unsubscribe?token={token}", null)).StatusCode);
        Assert.Equal(first, await UnsubscribedAtAsync(api));
    }

    [Fact]
    public async Task A_mail_app_may_send_the_one_click_form_as_multipart()
    {
        var (api, _, _, token) = await SetUpAsync(pg);
        await using var _api = api;
        var oneClick = new MultipartFormDataContent { { new StringContent("One-Click"), "List-Unsubscribe" } };

        Assert.Equal(HttpStatusCode.NoContent, (await api.CreateClient().PostAsync($"/api/unsubscribe?token={token}", oneClick)).StatusCode);
        Assert.NotNull(await UnsubscribedAtAsync(api));
    }

    [Fact]
    public async Task Opening_the_link_or_a_bad_token_changes_nothing()
    {
        var (api, _, _, token) = await SetUpAsync(pg);
        await using var _api = api;
        var client = api.CreateClient();

        // Mail scanners open links with GET. That is refused (401 before the method is even checked) and changes nothing.
        Assert.False((await client.GetAsync($"/api/unsubscribe?token={token}")).IsSuccessStatusCode);
        var forged = (token[0] == 'A' ? 'B' : 'A') + token[1..];
        var refused = await client.PostAsync($"/api/unsubscribe?token={forged}", null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("This unsubscribe link is not valid.",
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/unsubscribe", null)).StatusCode);
        Assert.Null(await UnsubscribedAtAsync(api));
    }

    [Fact]
    public async Task The_dashboard_shows_alerts_off_and_switching_them_on_resubscribes()
    {
        var (api, asha, _, token) = await SetUpAsync(pg);
        await using var _api = api;
        await api.CreateClient().PostAsync($"/api/unsubscribe?token={token}", null);

        var dashboard = await asha.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.False(dashboard.GetProperty("alertsEnabled").GetBoolean());

        await asha.PutAsJsonAsync("/api/me/alerts", new { enabled = false });
        Assert.NotNull(await UnsubscribedAtAsync(api)); // pausing keeps the unsubscribe
        await asha.PutAsJsonAsync("/api/me/alerts", new { enabled = true });

        Assert.Null(await UnsubscribedAtAsync(api));
        Assert.True((await asha.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("alertsEnabled").GetBoolean());
    }

    [Fact]
    public async Task After_unsubscribing_the_user_can_say_why_or_turn_alerts_back_on()
    {
        var (api, _, id, token) = await SetUpAsync(pg);
        await using var _api = api;
        var client = api.CreateClient();

        // Before unsubscribing, a reason is not kept.
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/unsubscribe/reason?token={token}", new { reason = "found_job" })).StatusCode);
        await using (var db = api.NewContext()) Assert.Null((await db.Users.SingleAsync()).UnsubscribeReason);

        await client.PostAsync($"/api/unsubscribe?token={token}", null);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/unsubscribe/reason?token={token}", new { reason = "spam" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/unsubscribe/reason?token={token}", new { reason = "other", note = new string('x', 501) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/unsubscribe/reason?token=bad", new { reason = "other" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/unsubscribe/reason?token={token}", new { reason = "too_many_emails", note = "  Once a week is enough.  " })).StatusCode);
        await using (var db = api.NewContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == id);
            Assert.Equal(("too_many_emails", "Once a week is enough."), (user.UnsubscribeReason, user.UnsubscribeNote));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/unsubscribe/undo?token={token}", null)).StatusCode);
        await using (var db = api.NewContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == id);
            Assert.Equal((null, null, null, true), (user.UnsubscribedAt, user.UnsubscribeReason, user.UnsubscribeNote, user.AlertsEnabled));
        }
    }
}
