using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminJobSearchEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/job-search";
    private const string Key = "0123456789abcdef9f3c";

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static JsonElement Api(JsonElement answer, string code) =>
        answer.GetProperty("apis").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code);

    private static object Values(
        string[]? terms = null, string[]? countries = null, string[]? locations = null, int age = 3, int results = 50, int keep = 14) => new
    {
        searchTerms = terms ?? ["data analyst"], countries = countries ?? ["in"], locations = locations ?? ["India"],
        maxAgeDays = age, resultsPerPage = results, keepDays = keep,
    };

    private static Task<HttpResponseMessage> SetAsync(HttpClient admin, string code, object changes) =>
        admin.PutAsJsonAsync($"/api/admin/job-apis/{code}", changes);

    [Fact]
    public async Task Only_admins_can_see_or_change_the_job_search()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PutAsJsonAsync(Url, Values())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SetAsync(user, "adzuna", new { isEnabled = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsync("/api/admin/job-apis/adzuna/test", null)).StatusCode);
    }

    [Fact]
    public async Task Starts_with_the_defaults_and_no_keys()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var answer = await admin.GetFromJsonAsync<JsonElement>(Url);

        Assert.Equal(answer.GetProperty("defaults").GetRawText(), answer.GetProperty("settings").GetRawText());
        Assert.Equal(["adzuna", "google_jobs", "jsearch", "bright_data", "greenhouse", "lever", "ashby", "smartrecruiters", "workday"], answer.GetProperty("apis").EnumerateArray().Select(a => a.GetProperty("code").GetString()));
        var adzuna = Api(answer, "adzuna");
        Assert.False(adzuna.GetProperty("apiKey").GetProperty("isSet").GetBoolean());
        Assert.Equal(14 * 8, adzuna.GetProperty("searchCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, Api(answer, "jsearch").GetProperty("appId").ValueKind);
        Assert.Equal(JsonValueKind.Null, Api(answer, "greenhouse").GetProperty("apiKey").ValueKind);
        Assert.Equal(3, answer.GetProperty("runsPerDay").GetInt32());
    }

    [Fact]
    public async Task A_key_is_stored_encrypted_and_never_comes_back()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var response = await SetAsync(admin, "adzuna", new { appId = " my-id ", apiKey = Key, callsPerRun = 25 });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        Assert.DoesNotContain(Key, body);
        var adzuna = Api(JsonDocument.Parse(body).RootElement, "adzuna");
        Assert.Equal("9f3c", adzuna.GetProperty("apiKey").GetProperty("ending").GetString());
        Assert.Equal(JsonValueKind.Null, adzuna.GetProperty("appId").GetProperty("ending").ValueKind); // too short to show a part
        Assert.True(adzuna.GetProperty("appId").GetProperty("isSet").GetBoolean());
        Assert.Equal(25, adzuna.GetProperty("callsPerRun").GetInt32());

        await using var db = api.NewContext();
        var row = await db.JobApis.SingleAsync(a => a.Code == "adzuna");
        Assert.StartsWith("v1:", row.ApiKeyEncrypted);
        Assert.DoesNotContain("my-id", row.AppIdEncrypted);
        var entry = await db.AuditLogs.SingleAsync();
        Assert.Equal(("job-api.update", "job_api", "adzuna"), (entry.Action, entry.EntityType, entry.EntityId));
        Assert.DoesNotContain(Key, entry.BeforeJson + entry.AfterJson);
        Assert.Contains("\"apiKey\": \"changed\"", entry.AfterJson);

        // The same values again change nothing. Without a key in the request the saved one stays.
        await Json(await SetAsync(admin, "adzuna", new { apiKey = Key, callsPerRun = 25 }));
        Assert.Equal(1, await db.AuditLogs.CountAsync());
        Assert.True(Api(await Json(await SetAsync(admin, "adzuna", new { isEnabled = false })), "adzuna").GetProperty("apiKey").GetProperty("isSet").GetBoolean());

        var removed = Api(await Json(await SetAsync(admin, "adzuna", new { apiKey = "", appId = "" })), "adzuna");
        Assert.False(removed.GetProperty("apiKey").GetProperty("isSet").GetBoolean());
        Assert.False(removed.GetProperty("isEnabled").GetBoolean());
    }

    [Fact]
    public async Task A_new_key_clears_what_went_wrong_with_the_old_one()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using (var db = api.NewContext())
            await db.JobApis.Where(a => a.Code == "jsearch").ExecuteUpdateAsync(set => set
                .SetProperty(a => a.LastStatus, "failed").SetProperty(a => a.LastError, "check the key").SetProperty(a => a.ConsecutiveFailures, (short)4));

        var health = await admin.GetStringAsync("/api/admin/health");
        Assert.Contains("JSearch failed in the last 4 runs: check the key", health);
        Assert.Contains("job-api-no-key", health);

        var jsearch = Api(await Json(await SetAsync(admin, "jsearch", new { apiKey = Key })), "jsearch");
        Assert.Equal(JsonValueKind.Null, jsearch.GetProperty("lastError").ValueKind);
        Assert.Equal(0, jsearch.GetProperty("consecutiveFailures").GetInt32());
        Assert.DoesNotContain("job-api-failing", await admin.GetStringAsync("/api/admin/health"));
    }

    [Fact]
    public async Task A_key_that_cannot_be_read_any_more_can_be_removed_or_replaced()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using (var db = api.NewContext())
            await db.JobApis.Where(a => a.Code == "adzuna").ExecuteUpdateAsync(set => set.SetProperty(a => a.ApiKeyEncrypted, "v1:AAAA"));

        var saved = Api(await admin.GetFromJsonAsync<JsonElement>(Url), "adzuna").GetProperty("apiKey");
        Assert.Equal((true, false), (saved.GetProperty("isSet").GetBoolean(), saved.GetProperty("isReadable").GetBoolean()));
        // It has a key but no app id, so it is still not used.
        Assert.Contains("Adzuna, Bright Data, Google Jobs, JSearch: no key yet", (await admin.GetFromJsonAsync<JsonElement>("/api/admin/health"))
            .GetProperty("attention").EnumerateArray().Select(a => a.GetProperty("message").GetString()).Single(m => m!.Contains("no key yet")));

        var removed = Api(await Json(await SetAsync(admin, "adzuna", new { apiKey = "" })), "adzuna").GetProperty("apiKey");
        Assert.False(removed.GetProperty("isSet").GetBoolean());
    }

    [Fact]
    public async Task Refuses_what_an_api_does_not_have()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        async Task Refused(HttpStatusCode status, string code, object changes) =>
            Assert.Equal(status, (await SetAsync(admin, code, changes)).StatusCode);

        await Refused(HttpStatusCode.NotFound, "monster", new { isEnabled = true });
        await Refused(HttpStatusCode.BadRequest, "greenhouse", new { apiKey = Key });
        await Refused(HttpStatusCode.BadRequest, "jsearch", new { appId = "id-1" });
        await Refused(HttpStatusCode.BadRequest, "jsearch", new { apiKey = "two words" });
        await Refused(HttpStatusCode.BadRequest, "jsearch", new { apiKey = "a\r\nX-Other: 1" });
        await Refused(HttpStatusCode.BadRequest, "adzuna", new { callsPerRun = 0 });
        await Refused(HttpStatusCode.BadRequest, "adzuna", new { callsPerRun = 101 });
        Assert.Empty(await api.NewContext().AuditLogs.ToListAsync());

        Assert.False(Api(await Json(await SetAsync(admin, "greenhouse", new { isEnabled = false })), "greenhouse").GetProperty("isEnabled").GetBoolean());
    }

    [Fact]
    public async Task What_is_searched_is_tidied_saved_and_audited()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var saved = await Json(await admin.PutAsJsonAsync(Url, Values(
            terms: [" AI  Engineer", "ai engineer", "", "Data Analyst"], countries: ["IN", "us"], locations: ["  India "], age: 7, results: 20, keep: 30)));

        var settings = saved.GetProperty("settings");
        Assert.Equal(["ai engineer", "data analyst"], settings.GetProperty("searchTerms").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(["in", "us"], settings.GetProperty("countries").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(["India"], settings.GetProperty("locations").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(4, Api(saved, "adzuna").GetProperty("searchCount").GetInt32());

        await using var db = api.NewContext();
        var row = await db.JobSearchSettings.SingleAsync();
        Assert.Equal((7, 20, 30), (row.MaxAgeDays, row.ResultsPerPage, row.KeepDays));
        Assert.Equal("job-search.update", (await db.AuditLogs.SingleAsync()).Action);
        await Json(await admin.PutAsJsonAsync(Url, saved.GetProperty("settings")));
        Assert.Equal(1, await db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task Refuses_a_search_that_is_not_valid()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        foreach (var values in new[]
        {
            Values(terms: []), Values(terms: [" "]), Values(terms: [new string('x', 101)]), Values(terms: Enumerable.Range(1, 51).Select(i => $"w{i}").ToArray()),
            Values(countries: []), Values(countries: ["xx"]), Values(locations: []), Values(age: 0), Values(age: 31), Values(results: 9), Values(results: 51), Values(keep: 2),
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(Url, values)).StatusCode);
        Assert.Contains("Adzuna has no jobs for: xx", await (await admin.PutAsJsonAsync(Url, Values(countries: ["xx"]))).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_test_makes_one_search_and_stores_nothing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/admin/job-apis/adzuna/test", null)).StatusCode); // no key yet
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/admin/job-apis/greenhouse/test", null)).StatusCode);

        await Json(await SetAsync(admin, "adzuna", new { appId = "my-id", apiKey = Key }));
        api.SearchAnswer = (HttpStatusCode.OK, """
            {"results":[{"title":"Software Developer","redirect_url":"https://a.com/1"},{"title":"Cook","redirect_url":"https://a.com/2"}]}
            """);
        var test = await Json(await admin.PostAsync("/api/admin/job-apis/adzuna/test", null));
        Assert.True(test.GetProperty("works").GetBoolean());
        Assert.Equal((2, 1), (test.GetProperty("jobs").GetInt32(), test.GetProperty("matching").GetInt32()));
        Assert.Equal("software developer in IN", test.GetProperty("search").GetString());
        Assert.Empty(await api.NewContext().Jobs.ToListAsync());

        api.SearchAnswer = (HttpStatusCode.Unauthorized, $$"""{"display":"Bad key {{Key}}"}""");
        var failed = await (await admin.PostAsync("/api/admin/job-apis/adzuna/test", null)).Content.ReadAsStringAsync();
        Assert.Contains("\"works\":false", failed);
        Assert.Contains("check the key", failed);
        Assert.DoesNotContain(Key, failed);
    }

    [Fact]
    public async Task Companies_from_an_api_can_be_filtered_and_given_a_type_but_have_no_board()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using var db = api.NewContext();
        db.Companies.Add(new Company { Name = "Found Ltd", AtsType = Company.FromApi, AtsSlug = "found", CompanyTypeId = CompanyType.OtherId });
        db.Companies.Add(new Company { Name = "Board Co", AtsSlug = "board", CompanyTypeId = 2 });
        await db.SaveChangesAsync();

        var found = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/companies?fromApi=true")).GetProperty("items").EnumerateArray().Single();
        Assert.True(found.GetProperty("isFromApi").GetBoolean());
        Assert.Equal("Board Co", (await admin.GetFromJsonAsync<JsonElement>("/api/admin/companies?fromApi=false")).GetProperty("items")[0].GetProperty("name").GetString());
        // The health page counts only companies with a board.
        Assert.Equal(1, (await admin.GetFromJsonAsync<JsonElement>("/api/admin/health")).GetProperty("companies").GetProperty("total").GetInt32());

        var saved = await Json(await admin.PutAsJsonAsync($"/api/admin/companies/{found.GetProperty("id").GetInt32()}", new { name = "Found", slug = "ignored", companyTypeId = 3 }));
        Assert.Equal(("Startup", "found"), (saved.GetProperty("companyType").GetString(), saved.GetProperty("slug").GetString()));

        var clash = await admin.PostAsJsonAsync("/api/admin/companies", new { name = "found", slug = "foundboard", companyTypeId = 2 });
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Contains("Edit that one and choose its board type", await clash.Content.ReadAsStringAsync());

        var withBoard = await Json(await admin.PutAsJsonAsync($"/api/admin/companies/{found.GetProperty("id").GetInt32()}",
            new { name = "Found", slug = "foundboard", companyTypeId = 3, atsType = "ashby" }));
        Assert.Equal(("ashby", "foundboard", false), (withBoard.GetProperty("atsType").GetString(), withBoard.GetProperty("slug").GetString(), withBoard.GetProperty("isFromApi").GetBoolean()));
    }

    [Fact]
    public async Task The_monthly_limit_is_shown_with_the_calls_and_can_be_changed_or_removed()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using (var db = api.NewContext())
        {
            var month = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            db.JobApiCalls.AddRange(
                new JobApiCalls { Code = "jsearch", Month = month, Calls = 99 }, new JobApiCalls { Code = "jsearch", Month = month.AddMonths(-1), Calls = 500 });
            await db.SaveChangesAsync();
        }

        var answer = await admin.GetFromJsonAsync<JsonElement>(Url);
        var jsearch = Api(answer, "jsearch");
        Assert.Equal((99, 100, 1, 100), (jsearch.GetProperty("callsThisMonth").GetInt32(), jsearch.GetProperty("monthlyLimit").GetInt32(),
            jsearch.GetProperty("defaultCallsPerRun").GetInt32(), jsearch.GetProperty("defaultMonthlyLimit").GetInt32()));
        Assert.Equal(25, Api(answer, "adzuna").GetProperty("defaultCallsPerRun").GetInt32());
        Assert.Equal(JsonValueKind.Null, Api(answer, "greenhouse").GetProperty("monthlyLimit").ValueKind);

        await Json(await SetAsync(admin, "jsearch", new { apiKey = Key }));
        api.SearchAnswer = (HttpStatusCode.OK, """{"data":[]}""");
        var works = await Json(await admin.PostAsync("/api/admin/job-apis/jsearch/test", null));
        Assert.Equal((true, 100), (works.GetProperty("works").GetBoolean(), works.GetProperty("callsThisMonth").GetInt32()));
        var refused = await Json(await admin.PostAsync("/api/admin/job-apis/jsearch/test", null));
        Assert.Equal((false, 100), (refused.GetProperty("works").GetBoolean(), refused.GetProperty("callsThisMonth").GetInt32()));
        Assert.Contains("Monthly limit reached", refused.GetProperty("error").GetString());

        var raised = Api(await Json(await SetAsync(admin, "jsearch", new { monthlyLimit = 300 })), "jsearch");
        Assert.Equal(300, raised.GetProperty("monthlyLimit").GetInt32());
        Assert.Equal(JsonValueKind.Null, Api(await Json(await SetAsync(admin, "jsearch", new { monthlyLimit = 0 })), "jsearch").GetProperty("monthlyLimit").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(admin, "jsearch", new { monthlyLimit = -1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAsync(admin, "jsearch", new { monthlyLimit = 1_000_001 })).StatusCode);
    }

    [Fact]
    public async Task Bright_data_works_with_a_key_only_and_can_have_a_zone()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var bright = Api(await admin.GetFromJsonAsync<JsonElement>(Url), "bright_data");
        Assert.Equal(("Bright Data", 55, false), (bright.GetProperty("name").GetString(), bright.GetProperty("callsPerRun").GetInt32(), bright.GetProperty("needsAppId").GetBoolean()));

        await Json(await SetAsync(admin, "bright_data", new { apiKey = Key }));
        api.SearchAnswer = (HttpStatusCode.OK, """{"general":{},"jobs":{"items":[{"title":"Software Developer","company":"Acme","link":"https://a.com/1"}]}}""");
        var test = await Json(await admin.PostAsync("/api/admin/job-apis/bright_data/test", null));
        Assert.Equal((true, 1), (test.GetProperty("works").GetBoolean(), test.GetProperty("jobs").GetInt32()));
        Assert.True(Api(await Json(await SetAsync(admin, "bright_data", new { appId = "my_zone" })), "bright_data").GetProperty("appId").GetProperty("isSet").GetBoolean());
    }
}
