using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Api.Auth;
using JobAlert.Core.Email;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class PasswordEndpointTests(PostgresFixture pg)
{
    private const string Password = "Correct-Horse-1";
    private const string NewPassword = "Battery-Staple-2";
    private const string Email = "ravi@example.com";

    private async Task<ApiFactory> NewApiAsync() => new(await pg.CreateDatabaseAsync());

    private static Task<HttpResponseMessage> AskLinkAsync(ApiFactory api, string email = Email) =>
        api.CreateClient().PostAsJsonAsync("/api/auth/password/link", new { email });

    /// <summary>Asks for a link and returns the token in the email.</summary>
    private static async Task<string> GetTokenAsync(ApiFactory api, string email = Email)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await AskLinkAsync(api, email)).StatusCode);
        var sent = api.Emails.Sent[^1];
        Assert.Equal(email, sent.ToAddress);
        var link = sent.TextBody.Split('\n').Single(l => l.StartsWith("https://"));
        Assert.StartsWith("https://fletchwise.example/set-password#token=", link);
        return link.Split("#token=")[1];
    }

    private static Task<HttpResponseMessage> SetAsync(
        HttpClient client, string token, string password = Password, string? username = "ravi.k") =>
        client.PostAsJsonAsync("/api/auth/password", new { token, password, username, fullName = "Ravi Kumar" });

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string login, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/password/sign-in", new { login, password });

    /// <summary>Signs up with a password, and returns a client with the session.</summary>
    private static async Task<HttpClient> SignUpAsync(ApiFactory api, string email = Email, string username = "ravi.k")
    {
        var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await SetAsync(client, await GetTokenAsync(api, email), username: username)).StatusCode);
        return client;
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();

    [Fact]
    public async Task Signing_up_creates_the_user_only_after_the_email_is_proved()
    {
        await using var api = await NewApiAsync();
        var token = await GetTokenAsync(api);
        await using (var before = api.NewContext()) Assert.False(await before.Users.AnyAsync());
        var client = api.CreateClient();
        var info = await (await client.PostAsJsonAsync("/api/auth/password/link/info", new { token }))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Email, info.GetProperty("email").GetString());
        Assert.True(info.GetProperty("isNewAccount").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await SetAsync(client, token, username: "Ravi.K")).StatusCode);

        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal(Email, me.GetProperty("email").GetString());
        Assert.Equal("Ravi Kumar", me.GetProperty("fullName").GetString());
        Assert.Equal("ravi.k", me.GetProperty("username").GetString());
        Assert.True(me.GetProperty("hasPassword").GetBoolean());
        await using var db = api.NewContext();
        var user = await db.Users.SingleAsync();
        Assert.Null(user.GoogleSub);
        Assert.DoesNotContain(Password, user.PasswordHash);
    }

    [Theory]
    [InlineData("RAVI@example.com ")]
    [InlineData("Ravi.K")]
    public async Task Signs_in_with_the_email_or_the_username(string login)
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, login)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_user_get_the_same_answer()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        await api.SignedInClientAsync("asha"); // Google only, so there is no password to guess

        var titles = new HashSet<string?>();
        foreach (var login in new[] { Email, "nobody@example.com", "asha@example.com" })
        {
            var response = await SignInAsync(api.CreateClient(), login, "Wrong-Password-9");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            titles.Add(await TitleAsync(response));
        }
        Assert.Single(titles);
    }

    /// <summary>A client whose requests reach nginx from this address.</summary>
    private static HttpClient ClientAt(ApiFactory api, string address)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        return client;
    }

    [Fact]
    public async Task Guessing_locks_out_the_guesser_but_not_the_owner()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        var client = ClientAt(api, "203.0.113.1");
        // Switching between email and username gives no extra guesses.
        for (var i = 0; i < AttemptLimiter.WrongPasswordsPer15Minutes; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, i % 2 == 0 ? Email : "ravi.k", "Wrong-Password-9")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await SignInAsync(client, Email)).StatusCode); // even when right
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(ClientAt(api, "203.0.113.2"), Email)).StatusCode);
    }

    [Fact]
    public async Task Signing_in_correctly_is_not_counted()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        for (var i = 0; i < AttemptLimiter.WrongPasswordsPer15Minutes + 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), Email)).StatusCode);
    }

    [Fact]
    public void Guessing_from_many_addresses_is_stopped_too()
    {
        using var limiter = new AttemptLimiter();
        for (var i = 0; i < AttemptLimiter.WrongPasswordsPerAccountPer15Minutes; i++)
        {
            Assert.True(limiter.MayTryPassword("ravi", $"address {i / 5}"));
            limiter.CountWrongPassword("ravi", $"address {i / 5}");
        }
        Assert.False(limiter.MayTryPassword("ravi", "a new address"));
        Assert.True(limiter.MayTryPassword("asha", "a new address"));
    }

    [Fact]
    public async Task A_made_up_client_address_gives_no_extra_attempts()
    {
        await using var api = await NewApiAsync();
        async Task<HttpStatusCode> TryAsync(string peer, string forwardedFor)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password/link/info") { Content = JsonContent.Create(new { token = "x" }) };
            request.Headers.Add(ApiFactory.PeerHeader, peer);
            request.Headers.Add("X-Forwarded-For", forwardedFor);
            return (await api.CreateClient().SendAsync(request)).StatusCode;
        }

        // Straight to the API, so not from a trusted proxy: the header is ignored.
        for (var i = 1; i <= 30; i++) Assert.Equal(HttpStatusCode.BadRequest, await TryAsync("198.51.100.7", $"203.0.113.{i}"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await TryAsync("198.51.100.7", "203.0.113.31"));

        // Through nginx, which adds the real address last: what the client wrote before it is ignored.
        for (var i = 1; i <= 30; i++) Assert.Equal(HttpStatusCode.BadRequest, await TryAsync("172.18.0.4", $"203.0.113.{i}, 198.51.100.8"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await TryAsync("172.18.0.4", "203.0.113.31, 198.51.100.8"));
    }

    [Theory]
    [InlineData("172.16.0.0/12, fd00::/8", 2, true)]
    [InlineData("", 1, true)]
    [InlineData("nginx", 1, false)]
    [InlineData("172.16.0.0/12", 0, false)]
    public void Proxy_settings_are_checked(string networks, int hops, bool valid) =>
        Assert.Equal(valid, new ProxyOptions { TrustedNetworks = networks, Hops = hops }.IsValid);

    [Theory]
    [InlineData("203.0.113.9", "::ffff:203.0.113.9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)] // the same /64 network
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    public void Addresses_of_one_client_count_together(string first, string second, bool same)
    {
        static string Read(string address) =>
            new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse(address) } }.GetClientAddress();
        Assert.Equal(same, Read(first) == Read(second));
    }

    [Fact]
    public async Task One_address_cannot_try_many_accounts()
    {
        await using var api = await NewApiAsync();
        var client = api.CreateClient();
        HttpResponseMessage last = null!;
        for (var i = 0; i < 31; i++) last = await client.PostAsJsonAsync("/api/auth/password/link/info", new { token = "x" });

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.StartsWith("Too many attempts", await TitleAsync(last));
        var other = ClientAt(api, "203.0.113.9"); // is not affected
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/auth/password/link/info", new { token = "x" })).StatusCode);
    }

    [Fact]
    public async Task A_forgotten_password_is_replaced_and_old_sessions_end()
    {
        await using var api = await NewApiAsync();
        var oldSession = await SignUpAsync(api);
        var unused = await GetTokenAsync(api);
        var token = await GetTokenAsync(api);
        await Task.Delay(1100); // sessions store their start in whole seconds
        var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await SetAsync(client, token, NewPassword, username: "someone.else")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await oldSession.GetAsync("/api/me")).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal("ravi.k", me.GetProperty("username").GetString()); // the link does not rename anyone
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, Email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, Email, NewPassword)).StatusCode);
        // Both the used link and the older one are worthless now.
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(client, token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(client, unused)).StatusCode);
    }

    [Fact]
    public async Task Links_and_sessions_cannot_stand_in_for_each_other()
    {
        await using var api = await NewApiAsync();
        var linkToken = await GetTokenAsync(api);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={linkToken}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().SendAsync(request)).StatusCode);

        var signedIn = await SetAsync(api.CreateClient(), linkToken);
        var session = signedIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=', 2)[1];
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(api.CreateClient(), session)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(api.CreateClient(), "not-a-token")).StatusCode);
    }

    [Fact]
    public async Task Asking_for_a_link_never_shows_whether_the_account_exists()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        api.Emails.Sent.Clear();

        Assert.Equal(HttpStatusCode.Accepted, (await AskLinkAsync(api)).StatusCode); // disabled: no email
        Assert.Empty(api.Emails.Sent);
        for (var i = 0; i < AttemptLimiter.LinksPerHour + 1; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await AskLinkAsync(api, "new@example.com")).StatusCode);
        Assert.Equal(AttemptLimiter.LinksPerHour, api.Emails.Sent.Count);
    }

    [Fact]
    public async Task A_link_that_cannot_be_sent_is_reported()
    {
        await using var api = await NewApiAsync();
        api.Emails.Result = SendResult.Transient("down");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await AskLinkAsync(api)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskLinkAsync(api, "Ravi <ravi@example.com>")).StatusCode);
    }

    [Fact]
    public async Task A_google_user_sets_a_first_password_and_needs_it_to_change_it()
    {
        await using var api = await NewApiAsync();
        var client = await api.SignedInClientAsync("asha");
        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("hasPassword").GetBoolean());

        var first = await client.PutAsJsonAsync("/api/me/password", new { newPassword = Password, username = "asha" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode); // this device stays signed in
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), "asha")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/me/password", new { newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync("/api/me/password", new { currentPassword = "Wrong-1", newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PutAsJsonAsync("/api/me/password", new { currentPassword = Password, newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), "asha", NewPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.CreateClient().PutAsJsonAsync("/api/me/password", new { newPassword = Password })).StatusCode);
    }

    [Fact]
    public async Task A_first_password_needs_a_recent_google_sign_in_or_the_link()
    {
        await using var api = await NewApiAsync();
        await api.SignedInClientAsync("asha");
        Guid id;
        await using (var db = api.NewContext()) id = (await db.Users.SingleAsync()).Id;
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", $"{SessionCookie.Name}={SessionFrom(id, DateTime.UtcNow.AddMinutes(-11))}");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/me/password", new { newPassword = Password })).StatusCode);

        var token = await GetTokenAsync(api, "asha@example.com");
        Assert.Equal(HttpStatusCode.OK, (await SetAsync(api.CreateClient(), token, username: "asha")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), "asha")).StatusCode);
    }

    private static string SessionFrom(Guid userId, DateTime start) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = SessionCookie.Issuer, Audience = SessionCookie.Issuer,
            IssuedAt = start, NotBefore = start, Expires = start.AddDays(7),
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString() },
            SigningCredentials = new SigningCredentials(
                SessionCookie.SigningKey(new JwtOptions { Key = ApiFactory.JwtKey }), SecurityAlgorithms.HmacSha256),
        });

    [Fact]
    public async Task The_user_is_told_about_a_new_password_but_not_when_signing_up()
    {
        await using var api = await NewApiAsync();
        var client = await SignUpAsync(api);
        async Task<int> NoticesAsync(int expected)
        {
            // The email goes out just after the response.
            for (var i = 0; i < 50 && Count() < expected; i++) await Task.Delay(50);
            return Count();
            int Count() => api.Emails.Sent.ToArray().Count(e => e.ToAddress == Email && e.Subject == "Your Fletchwise password was changed");
        }

        await client.PutAsJsonAsync("/api/me/password", new { currentPassword = Password, newPassword = NewPassword });
        Assert.Equal(1, await NoticesAsync(1)); // so there was none for signing up

        Assert.Equal(HttpStatusCode.OK, (await SetAsync(api.CreateClient(), await GetTokenAsync(api))).StatusCode);
        Assert.Equal(2, await NoticesAsync(2));
    }

    [Fact]
    public async Task Google_opens_the_account_made_with_a_password()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api, "asha@example.com", "asha");

        await api.SignedInClientAsync("asha");

        await using var db = api.NewContext();
        Assert.Equal("sub-asha", (await db.Users.SingleAsync()).GoogleSub);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(api.CreateClient(), "asha")).StatusCode);
    }

    [Fact]
    public async Task A_username_belongs_to_one_user_and_is_required_to_sign_up()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        var token = await GetTokenAsync(api, "other@example.com");

        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(api.CreateClient(), token, username: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SetAsync(api.CreateClient(), token, username: "RAVI.K")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SetAsync(api.CreateClient(), token, username: "other")).StatusCode);
    }

    [Fact]
    public async Task A_listed_email_becomes_admin_and_a_disabled_user_is_refused()
    {
        await using var api = await NewApiAsync();
        var client = await SignUpAsync(api, "owner@example.com", "owner");
        Assert.Equal("admin", (await client.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("role").GetString());

        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        Assert.Equal(HttpStatusCode.Forbidden, (await SignInAsync(client, "owner")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, "owner", "Wrong-Password-9")).StatusCode);
    }

    [Fact]
    public async Task The_migration_can_be_undone_with_password_users()
    {
        await using var api = await NewApiAsync();
        await SignUpAsync(api);
        await SignUpAsync(api, "second@example.com", "second");
        await using var db = api.NewContext();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync("WorkerOutbox");
        await migrator.MigrateAsync();

        Assert.Equal(2, await db.Users.CountAsync());
    }

    [Theory]
    [InlineData("Abcdef1!", null)]
    [InlineData("Abc1!", "8 characters")]
    [InlineData("ABCDEF1!", "lower-case")]
    [InlineData("abcdef1!", "upper-case")]
    [InlineData("Abcdefg!", "number")]
    [InlineData("Abcdefg1", "symbol")]
    public void A_password_needs_all_five_rules(string password, string? missing)
    {
        var problem = PasswordRules.Check(password);
        if (missing is null) Assert.Null(problem);
        else Assert.Contains(missing, problem);
    }

    [Theory]
    [InlineData("ravi_k.1", true)]
    [InlineData("ab", false)]
    [InlineData("ravi@example.com", false)]
    [InlineData(".ravi", false)]
    [InlineData("ravi\n", false)]
    public void Usernames_have_a_simple_form(string username, bool valid) =>
        Assert.Equal(valid, PasswordRules.IsUsername(username));
}
