using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobAlert.Api.Admin;
using JobAlert.Core.Email;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminKeyAccessTests(PostgresFixture pg)
{
    private const string CodeUrl = "/api/admin/job-apis/keys/code";
    private const string KeysUrl = "/api/admin/job-apis/keys";
    private const string Key = "0123456789abcdef9f3c";

    private static string CodeIn(OutgoingEmail email) => Regex.Match(email.TextBody, @"Your code: (\d{6})").Groups[1].Value;

    private static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();

    [Fact]
    public async Task Only_admins_can_ask_for_a_code_or_read_keys()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PostAsync(CodeUrl, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsync(CodeUrl, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync(KeysUrl, new { code = "123456" })).StatusCode);
        Assert.Empty(api.Emails.Sent);
    }

    [Fact]
    public async Task The_emailed_code_shows_the_keys_once()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        (await admin.PutAsJsonAsync("/api/admin/job-apis/adzuna", new { appId = "my-id", apiKey = Key })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(KeysUrl, new { code = "123456" })).StatusCode);
        var sent = await admin.PostAsync(CodeUrl, null);
        var body = await sent.Content.ReadAsStringAsync();
        Assert.True(sent.IsSuccessStatusCode, body);
        var email = Assert.Single(api.Emails.Sent);
        var code = CodeIn(email);
        Assert.Equal("owner@example.com", email.ToAddress);
        Assert.Contains(code, email.HtmlBody);
        Assert.DoesNotContain(code, email.Subject);
        Assert.DoesNotContain(code, body);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(KeysUrl, new { code = Wrong(code) })).StatusCode);
        var answer = await admin.PostAsJsonAsync(KeysUrl, new { code });
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.True(answer.Headers.CacheControl!.NoStore);
        var row = Assert.Single((await answer.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray());
        Assert.Equal(("adzuna", "my-id", Key),
            (row.GetProperty("code").GetString(), row.GetProperty("appId").GetString(), row.GetProperty("apiKey").GetString()));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(KeysUrl, new { code })).StatusCode);
        await using var db = api.NewContext();
        var entry = await db.AuditLogs.SingleAsync(a => a.Action == "job-api.view-keys");
        Assert.Contains("Adzuna", entry.AfterJson);
        Assert.DoesNotContain(Key, entry.AfterJson);
        Assert.DoesNotContain(code, entry.AfterJson);
    }

    [Fact]
    public async Task A_code_that_could_not_be_emailed_says_so_and_can_be_asked_for_again()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        api.Emails.Result = SendResult.Transient("535 login failed");
        var refused = await admin.PostAsync(CodeUrl, null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.StartsWith("The code could not be emailed", await TitleAsync(refused));
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync(KeysUrl, new { code = CodeIn(api.Emails.Sent[0]) })).StatusCode);

        api.Emails.Result = SendResult.Accepted();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(CodeUrl, null)).StatusCode);
        var tooSoon = await admin.PostAsync(CodeUrl, null);
        Assert.Equal(HttpStatusCode.TooManyRequests, tooSoon.StatusCode);
        Assert.StartsWith("A code was sent less than a minute ago", await TitleAsync(tooSoon));
        Assert.Equal(2, api.Emails.Sent.Count);
    }
}

public class KeyCodesTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private readonly Guid _admin = Guid.NewGuid();

    private static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    [Fact]
    public void A_code_stops_after_ten_minutes_and_belongs_to_one_admin()
    {
        var codes = new KeyCodes(_clock);
        var code = codes.Create(_admin).Code!;
        Assert.Matches(@"^\d{6}$", code);
        Assert.NotNull(codes.Use(Guid.NewGuid(), code));
        _clock.Now += KeyCodes.Lifetime;
        Assert.NotNull(codes.Use(_admin, code));

        var next = codes.Create(_admin).Code!;
        _clock.Now += KeyCodes.Lifetime - TimeSpan.FromSeconds(1);
        Assert.Null(codes.Use(_admin, $" {next[..3]} {next[3..]} "));
    }

    [Fact]
    public void Five_wrong_tries_end_a_code()
    {
        var codes = new KeyCodes(_clock);
        var code = codes.Create(_admin).Code!;
        for (var i = 0; i < KeyCodes.MaxTries; i++) Assert.NotNull(codes.Use(_admin, Wrong(code)));
        Assert.NotNull(codes.Use(_admin, code));
    }

    [Fact]
    public void Only_five_codes_an_hour_and_one_a_minute()
    {
        var codes = new KeyCodes(_clock);
        for (var i = 0; i < KeyCodes.MaxCodesPerHour; i++)
        {
            Assert.NotNull(codes.Create(_admin).Code);
            Assert.Null(codes.Create(_admin).Code);
            _clock.Now += KeyCodes.Pause;
        }
        Assert.Null(codes.Create(_admin).Code);
        _clock.Now += TimeSpan.FromHours(1);
        Assert.NotNull(codes.Create(_admin).Code);
    }
}
