using System.Net;
using System.Text.Json;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminSettingsEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/settings";

    [Fact]
    public async Task Admins_see_the_running_settings_without_secrets()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        // "owner" is in Admin:Emails, so signing in makes them an admin.
        var client = await api.SignedInClientAsync("owner");

        var response = await client.GetAsync(Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(text).RootElement;
        Assert.Equal("5", json.GetProperty("Send").GetProperty("MaxAttempts").GetString());
        Assert.Equal("150", json.GetProperty("Send").GetProperty("IntervalSec").GetString());
        var backoff = json.GetProperty("Send").GetProperty("BackoffMinutes").EnumerateArray().Select(x => x.GetString());
        Assert.Equal(["1", "5", "15", "30", "60"], backoff);
        var smtp = json.GetProperty("Email").GetProperty("Smtp");
        Assert.Equal("smtp-relay.brevo.com", smtp.GetProperty("Host").GetString());
        Assert.Equal("***", smtp.GetProperty("Password").GetString());

        Assert.DoesNotContain("smtp-secret", text);
        Assert.DoesNotContain(ApiFactory.JwtKey, text);
        // Nothing else: no connection string, Jwt section or environment variables.
        Assert.Equal(
            ["Google", "Email", "Workers", "Recovery", "Fetch", "Prepare", "Send"],
            json.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Others_are_refused_and_a_removed_admin_loses_access_at_once()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await api.SignedInClientAsync("asha")).GetAsync(Url)).StatusCode);

        var admin = await api.SignedInClientAsync("owner");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Url)).StatusCode);
        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, "user"));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Url)).StatusCode);
    }
}
