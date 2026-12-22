using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class OtpEndpointTests(PostgresFixture pg)
{
    private const string SendUrl = "/api/otp/send";
    private const string VerifyUrl = "/api/otp/verify";
    private const string UsersUrl = "/api/admin/users";

    private static string CodeIn(OutgoingEmail email) => Regex.Match(email.TextBody, @"Your code: (\d{6})").Groups[1].Value;

    private static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task<Guid> SendAsync(HttpClient client, string purpose)
    {
        var sent = await client.PostAsJsonAsync(SendUrl, new { purpose });
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        return (await Json(sent)).GetProperty("challengeId").GetGuid();
    }

    private static Task<HttpResponseMessage> VerifyAsync(HttpClient client, Guid id, string code) =>
        client.PostAsJsonAsync(VerifyUrl, new { challengeId = id, code });

    private static async Task<bool> StatusAsync(HttpClient client, string purpose) =>
        (await Json(await client.GetAsync($"/api/otp/status?purpose={purpose}"))).GetProperty("verified").GetBoolean();

    /// <summary>The time limits are minutes and hours, so a test moves the stored times back instead of waiting.</summary>
    private static async Task AgeAsync(ApiFactory api, TimeSpan by)
    {
        await using var db = api.NewContext();
        await db.OtpChallenges.ExecuteUpdateAsync(s => s
            .SetProperty(c => c.CreatedAt, c => c.CreatedAt - by)
            .SetProperty(c => c.ExpiresAt, c => c.ExpiresAt - by)
            .SetProperty(c => c.VerifiedAt, c => c.VerifiedAt == null ? null : c.VerifiedAt - by));
    }

    [Fact]
    public async Task Needs_a_session_and_an_admin_for_the_admin_purposes()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PostAsJsonAsync(SendUrl, new { purpose = OtpPurposes.UserDisable })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync(SendUrl, new { purpose = OtpPurposes.UserDisable })).StatusCode);

        var admin = await api.SignedInClientAsync("owner");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(SendUrl, new { purpose = "delete_everything" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/otp/status?purpose=nope")).StatusCode);
        Assert.Empty(api.Emails.Sent);
    }

    [Fact]
    public async Task A_code_is_emailed_stored_hashed_and_verified_once()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var sent = await admin.PostAsJsonAsync(SendUrl, new { purpose = OtpPurposes.UserDisable });
        var body = await sent.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        var email = Assert.Single(api.Emails.Sent);
        var code = CodeIn(email);
        Assert.Equal("owner@example.com", email.ToAddress);
        Assert.DoesNotContain(code, body);
        Assert.DoesNotContain(code, email.Subject);
        Assert.DoesNotContain("owner@example.com", body);
        var id = (await Json(sent)).GetProperty("challengeId").GetGuid();
        await using (var db = api.NewContext())
        {
            var row = await db.OtpChallenges.SingleAsync();
            Assert.Equal((OtpPurposes.UserDisable, (short)5), (row.Purpose, row.AttemptsLeft));
            Assert.DoesNotContain(code, Convert.ToHexString(row.CodeHash) + Convert.ToBase64String(row.CodeHash));
            Assert.Null(row.VerifiedAt);
        }

        Assert.False(await StatusAsync(admin, OtpPurposes.UserDisable));
        var wrong = await Json(await VerifyAsync(admin, id, Wrong(code)));
        Assert.Equal((false, 4), (wrong.GetProperty("verified").GetBoolean(), wrong.GetProperty("attemptsLeft").GetInt32()));
        Assert.False(await StatusAsync(admin, OtpPurposes.UserDisable));

        var right = await Json(await VerifyAsync(admin, id, $" {code[..3]} {code[3..]} "));
        Assert.True(right.GetProperty("verified").GetBoolean());
        Assert.True(await StatusAsync(admin, OtpPurposes.UserDisable));
        Assert.False(await StatusAsync(admin, OtpPurposes.AdminRemove));

        // A code works once.
        Assert.Equal(HttpStatusCode.Gone, (await VerifyAsync(admin, id, code)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyAsync(admin, id, "12")).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_tries_end_a_code_even_for_the_right_one()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var id = await SendAsync(admin, OtpPurposes.AdminRemove);
        var code = CodeIn(api.Emails.Sent[0]);

        for (var i = 4; i >= 0; i--)
            Assert.Equal(i, (await Json(await VerifyAsync(admin, id, Wrong(code)))).GetProperty("attemptsLeft").GetInt32());
        Assert.Equal(HttpStatusCode.Gone, (await VerifyAsync(admin, id, code)).StatusCode);
        Assert.False(await StatusAsync(admin, OtpPurposes.AdminRemove));
    }

    [Fact]
    public async Task A_challenge_belongs_to_the_user_who_asked()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        api.Accounts["someone"] = new("sub-someone", "someone@example.com", "Someone", null);
        var owner = await api.SignedInClientAsync("owner");
        var other = await api.SignedInClientAsync("someone");
        var id = await SendAsync(owner, OtpPurposes.UserDisable);
        var code = CodeIn(api.Emails.Sent[0]);

        Assert.Equal(HttpStatusCode.NotFound, (await VerifyAsync(other, id, code)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await VerifyAsync(owner, Guid.NewGuid(), code)).StatusCode);
        Assert.False(await StatusAsync(other, OtpPurposes.UserDisable));
        // The other user's tries did not use up the owner's.
        Assert.True((await Json(await VerifyAsync(owner, id, code))).GetProperty("verified").GetBoolean());
    }

    [Fact]
    public async Task A_new_code_replaces_the_old_one_and_the_limits_hold()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var first = await SendAsync(admin, OtpPurposes.UserDisable);
        var firstCode = CodeIn(api.Emails.Sent[0]);

        var tooSoon = await admin.PostAsJsonAsync(SendUrl, new { purpose = OtpPurposes.UserDisable });
        Assert.Equal(HttpStatusCode.TooManyRequests, tooSoon.StatusCode);
        Assert.StartsWith("A code was sent less than a minute ago", (await Json(tooSoon)).GetProperty("title").GetString());
        // Another purpose has its own count.
        await SendAsync(admin, OtpPurposes.AdminRemove);

        await AgeAsync(api, TimeSpan.FromMinutes(2));
        var second = await SendAsync(admin, OtpPurposes.UserDisable);
        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.Gone, (await VerifyAsync(admin, first, firstCode)).StatusCode);
        Assert.True((await Json(await VerifyAsync(admin, second, CodeIn(api.Emails.Sent[^1])))).GetProperty("verified").GetBoolean());

        for (var i = 0; i < 3; i++)
        {
            await AgeAsync(api, TimeSpan.FromMinutes(2));
            await SendAsync(admin, OtpPurposes.UserDisable);
        }
        await AgeAsync(api, TimeSpan.FromMinutes(2));
        var perHour = await admin.PostAsJsonAsync(SendUrl, new { purpose = OtpPurposes.UserDisable });
        Assert.Equal(HttpStatusCode.TooManyRequests, perHour.StatusCode);
        Assert.Equal("Too many codes. Try again in an hour.", (await Json(perHour)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_code_that_could_not_be_emailed_leaves_nothing_behind()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        api.Emails.Result = SendResult.Transient("535 login failed");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await admin.PostAsJsonAsync(SendUrl, new { purpose = OtpPurposes.UserDisable })).StatusCode);
        await using (var db = api.NewContext()) Assert.False(await db.OtpChallenges.AnyAsync());

        api.Emails.Result = SendResult.Accepted();
        await SendAsync(admin, OtpPurposes.UserDisable);
    }

    [Fact]
    public async Task Removing_admin_and_disabling_need_their_own_flag_and_it_runs_out()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        api.Accounts["someone"] = new("sub-someone", "someone@example.com", "Someone", null);
        var admin = await api.SignedInClientAsync("owner");
        var asha = await api.SignedInClientAsync("asha");
        Guid ashaId;
        await using (var db = api.NewContext()) ashaId = (await db.Users.SingleAsync(u => u.Email == "asha@example.com")).Id;
        // Making an admin is a flag of its own: the other two do not open it.
        await api.UnlockAsync("owner", OtpPurposes.AdminRemove, OtpPurposes.UserDisable);
        var grantLocked = await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isAdmin = true });
        Assert.Equal(HttpStatusCode.Forbidden, grantLocked.StatusCode);
        Assert.Equal("otp_required", (await Json(grantLocked)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await asha.GetAsync(UsersUrl)).StatusCode);
        await using (var db = api.NewContext()) await db.OtpChallenges.ExecuteDeleteAsync();

        var grantId = await SendAsync(admin, OtpPurposes.AdminGrant);
        Assert.True((await Json(await VerifyAsync(admin, grantId, CodeIn(api.Emails.Sent[0])))).GetProperty("verified").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isAdmin = true })).StatusCode);
        // Making someone who is an admin already changes nothing, so it needs no code.
        await using (var db = api.NewContext()) await db.OtpChallenges.ExecuteDeleteAsync();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isAdmin = true })).StatusCode);
        api.Emails.Sent.Clear();

        // Without a code, nothing changes, and the answer says why.
        var locked = await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isActive = false });
        Assert.Equal(HttpStatusCode.Forbidden, locked.StatusCode);
        Assert.Equal("otp_required", (await Json(locked)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isAdmin = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await asha.GetAsync(UsersUrl)).StatusCode);

        // The disable code does not open "remove admin".
        var id = await SendAsync(admin, OtpPurposes.UserDisable);
        Assert.True((await Json(await VerifyAsync(admin, id, CodeIn(api.Emails.Sent[0])))).GetProperty("verified").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isAdmin = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isActive = false })).StatusCode);

        // Enabling needs no code, and the flag is over after 15 minutes.
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isActive = true })).StatusCode);
        await AgeAsync(api, TimeSpan.FromMinutes(16));
        Assert.False(await StatusAsync(admin, OtpPurposes.UserDisable));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync($"{UsersUrl}/{ashaId}", new { isActive = false })).StatusCode);
    }

    [Fact]
    public void Every_purpose_is_in_the_database_rule()
    {
        // The CHECK is built from OtpPurposes.All, so a purpose added there is allowed after its migration.
        Assert.Equal(OtpPurposes.All.Length, OtpPurposes.All.Distinct().Count());
        Assert.All(OtpPurposes.All, p => Assert.InRange(p.Length, 1, 30));
    }
}
