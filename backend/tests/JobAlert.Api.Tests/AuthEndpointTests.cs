using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using JobAlert.Api.Auth;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AuthEndpointTests(PostgresFixture pg)
{
    private async Task<ApiFactory> NewApiAsync(string environment = "Development") =>
        new(await pg.CreateDatabaseAsync(), environment);

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string account) =>
        client.PostAsJsonAsync("/api/auth/google", new { credential = account });

    /// <summary>GET /api/me with a hand-made session token.</summary>
    private static async Task<HttpStatusCode> GetMeWithTokenAsync(ApiFactory api, Guid userId, string key, DateTime expires)
    {
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = SessionCookie.Issuer,
            Audience = SessionCookie.Issuer,
            NotBefore = expires.AddDays(-2),
            IssuedAt = expires.AddDays(-2),
            Expires = expires,
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString() },
            SigningCredentials = new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        });
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={token}");
        return (await api.CreateClient().SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task First_sign_in_creates_the_user_and_starts_a_session()
    {
        await using var api = await NewApiAsync();
        var client = api.CreateClient();

        var response = await SignInAsync(client, "asha");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("user");
        Assert.Equal("asha@example.com", body.GetProperty("email").GetString());
        Assert.Equal("free", body.GetProperty("plan").GetString());
        Assert.Equal("user", body.GetProperty("role").GetString());
        Assert.False(body.GetProperty("onboardingCompleted").GetBoolean());

        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal(body.GetProperty("id").GetGuid(), me.GetProperty("id").GetGuid());

        await using var db = api.NewContext();
        var user = await db.Users.SingleAsync();
        Assert.Equal("sub-asha", user.GoogleSub);
        Assert.NotNull(user.LastLoginAt);
    }

    [Fact]
    public async Task Next_sign_in_finds_the_user_by_google_id_and_follows_a_new_email()
    {
        await using var api = await NewApiAsync();
        await api.SignedInClientAsync("asha");
        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, "Asha R."));
        api.Accounts["asha"] = api.Accounts["asha"] with { Email = "asha.new@example.com" };

        await api.SignedInClientAsync("asha");

        await using var after = api.NewContext();
        var user = await after.Users.SingleAsync();
        Assert.Equal("asha.new@example.com", user.Email);
        Assert.Equal("Asha R.", user.FullName); // a name edited by the user is kept
    }

    [Fact]
    public async Task First_sign_ins_at_the_same_time_create_one_user()
    {
        await using var api = await NewApiAsync();
        var client = api.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => SignInAsync(client, "asha")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await using var db = api.NewContext();
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [Fact]
    public async Task Another_google_account_cannot_take_over_a_user_with_the_same_email()
    {
        await using var api = await NewApiAsync();
        await api.SignedInClientAsync("asha");
        api.Accounts["other"] = new GoogleIdentity("sub-other", "asha@example.com", "Other", null);

        var response = await SignInAsync(api.CreateClient(), "other");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("unknown", HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.BadRequest)]
    public async Task A_bad_token_is_refused(string credential, HttpStatusCode expected)
    {
        await using var api = await NewApiAsync();

        var response = await SignInAsync(api.CreateClient(), credential);

        Assert.Equal(expected, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task An_account_from_the_time_of_passwords_is_opened_with_google_by_its_email()
    {
        await using var api = await NewApiAsync();
        await using (var db = api.NewContext())
        {
            db.Users.Add(new Core.Entities.User { Email = "asha@example.com", FullName = "Asha R", OnboardingCompleted = true });
            await db.SaveChangesAsync();
        }

        var response = await SignInAsync(api.CreateClient(), "asha");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var check = api.NewContext();
        var user = await check.Users.SingleAsync();
        Assert.Equal(("sub-asha", "Asha R", true), (user.GoogleSub, user.FullName, user.OnboardingCompleted));
    }

    [Fact]
    public async Task Removing_password_sign_in_can_be_undone_and_redone()
    {
        await using var api = await NewApiAsync();
        await SignInAsync(api.CreateClient(), "owner");
        await using var db = api.NewContext();
        db.Users.Add(new Core.Entities.User { Email = "old@example.com" }); // made when passwords existed
        await db.SaveChangesAsync();
        var migrator = db.GetService<IMigrator>();

        // Undo: the account without a Google id gets a placeholder that matches no Google account.
        await migrator.MigrateAsync("ProfileAndDashboard");
        var placeholder = await db.Users.AsNoTracking().Where(u => u.Email == "old@example.com").Select(u => u.GoogleSub).SingleAsync();
        Assert.StartsWith("none-", placeholder);

        // Redo: ClearGoogleIdPlaceholders empties it, so the owner of the old account can still get in with Google.
        await migrator.MigrateAsync();
        Assert.Equal(2, await db.Users.CountAsync());
        api.Accounts["old"] = new GoogleIdentity("sub-old", "old@example.com", "Old Account", null);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), "owner")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), "old")).StatusCode);
        var linked = await db.Users.AsNoTracking().Where(u => u.Email == "old@example.com").Select(u => u.GoogleSub).SingleAsync();
        Assert.Equal("sub-old", linked);
    }

    [Fact]
    public async Task Disabling_a_user_ends_the_session_and_blocks_sign_in()
    {
        await using var api = await NewApiAsync();
        var client = await api.SignedInClientAsync("asha");
        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SignInAsync(client, "asha")).StatusCode);
    }

    [Fact]
    public async Task Forged_and_expired_sessions_are_refused()
    {
        await using var api = await NewApiAsync();
        await api.SignedInClientAsync("asha");
        await using var db = api.NewContext();
        var id = (await db.Users.SingleAsync()).Id;
        var tomorrow = DateTime.UtcNow.AddDays(1);

        // The first line proves that the hand-made token is otherwise right.
        Assert.Equal(HttpStatusCode.OK, await GetMeWithTokenAsync(api, id, ApiFactory.JwtKey, tomorrow));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeWithTokenAsync(api, id, new string('x', 40), tomorrow));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeWithTokenAsync(api, id, ApiFactory.JwtKey, DateTime.UtcNow.AddHours(-1)));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeWithTokenAsync(api, Guid.NewGuid(), ApiFactory.JwtKey, tomorrow));
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        await using var api = await NewApiAsync();
        var client = await api.SignedInClientAsync("asha");

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task The_session_cookie_is_locked_down_outside_development()
    {
        await using var api = await NewApiAsync("Production");

        var response = await SignInAsync(api.CreateClient(), "asha");

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.StartsWith("fletchwisee_session=", cookie);
        Assert.Contains("; secure", cookie);
        Assert.Contains("; httponly", cookie);
        Assert.Contains("; samesite=strict", cookie);
    }
}
