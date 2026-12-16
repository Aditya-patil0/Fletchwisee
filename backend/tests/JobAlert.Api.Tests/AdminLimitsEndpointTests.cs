using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminLimitsEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/limits";

    private static readonly object Profile = new
    {
        fullName = "Asha Iyer", phone = "+919000000000", phoneCountry = "IN", phoneOnWhatsApp = true, city = "Pune, Maharashtra",
    };

    private static object Preferences(string[] locations) =>
        new { primaryRole = "Backend Engineer", secondaryRole = (string?)null, workModes = new[] { "hybrid" }, locations };

    private static object Skills(int skills = 3, int companies = 1) => new
    {
        skills = Enumerable.Range(1, skills).Select(i => $"Skill {i}").ToArray(), experience = "3–5 yrs",
        companyTypes = new[] { "product", "startup" }, dreamCompanies = Enumerable.Range(1, companies).Select(i => $"Company {i}").ToArray(),
        qualification = "B.Tech / B.E.",
    };

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, object details) => client.PutAsJsonAsync("/api/me/details", details);

    private static Task<HttpResponseMessage> SetAsync(HttpClient admin, int skillsMin = 3, int skillsMax = 6, int locationsMax = 2, int dreamCompaniesMax = 20) =>
        admin.PutAsJsonAsync(Url, new { skillsMin, skillsMax, locationsMax, dreamCompaniesMax });

    [Fact]
    public async Task Starts_with_the_defaults_and_shows_the_range_of_each_value()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var answer = await admin.GetFromJsonAsync<JsonElement>(Url);
        var limits = answer.GetProperty("limits");
        Assert.Equal((3, 6, 2, 20), (limits.GetProperty("skillsMin").GetInt32(), limits.GetProperty("skillsMax").GetInt32(),
            limits.GetProperty("locationsMax").GetInt32(), limits.GetProperty("dreamCompaniesMax").GetInt32()));
        Assert.Equal(100, answer.GetProperty("max").GetProperty("dreamCompaniesMax").GetInt32());
        Assert.Equal(1, answer.GetProperty("min").GetProperty("dreamCompaniesMax").GetInt32());
    }

    [Fact]
    public async Task Only_admins_can_read_or_change_the_limits()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SetAsync(user, dreamCompaniesMax: 50)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task A_change_is_saved_audited_and_sent_with_the_dashboard()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var saved = await SetAsync(admin, skillsMin: 2, skillsMax: 8, locationsMax: 4, dreamCompaniesMax: 40);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        Assert.Equal(40, (await admin.GetFromJsonAsync<JsonElement>(Url)).GetProperty("limits").GetProperty("dreamCompaniesMax").GetInt32());

        var user = await api.SignedInClientAsync("asha");
        var limits = (await user.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("limits");
        Assert.Equal((2, 8, 4, 40), (limits.GetProperty("skillsMin").GetInt32(), limits.GetProperty("skillsMax").GetInt32(),
            limits.GetProperty("locationsMax").GetInt32(), limits.GetProperty("dreamCompaniesMax").GetInt32()));

        await using var check = api.NewContext();
        var entry = await check.AuditLogs.SingleAsync();
        Assert.Equal(("limits.update", "limits"), (entry.Action, entry.EntityType));
        Assert.Equal(20, JsonDocument.Parse(entry.BeforeJson!).RootElement.GetProperty("dreamCompaniesMax").GetInt32());
        Assert.Equal(40, JsonDocument.Parse(entry.AfterJson!).RootElement.GetProperty("dreamCompaniesMax").GetInt32());

        // Saving the same values again changes nothing and adds no audit entry.
        Assert.True((await SetAsync(admin, 2, 8, 4, 40)).IsSuccessStatusCode);
        Assert.Equal(1, await check.AuditLogs.CountAsync());
    }

    [Theory]
    [InlineData(0, 6, 2, 20)]      // below the floor
    [InlineData(3, 31, 2, 20)]     // above the ceiling
    [InlineData(5, 4, 2, 20)]      // fewest skills more than the most
    [InlineData(3, 6, 0, 20)]
    [InlineData(3, 6, 2, 101)]
    public async Task Refuses_values_outside_their_range(int skillsMin, int skillsMax, int locationsMax, int dreamCompaniesMax)
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var response = await SetAsync(admin, skillsMin, skillsMax, locationsMax, dreamCompaniesMax);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await api.NewContext().AuditLogs.ToListAsync());
    }

    [Fact]
    public async Task The_profile_follows_the_limits_the_admin_set()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var user = await api.SignedInClientAsync("asha");
        Assert.True((await SaveAsync(user, new { profile = Profile })).IsSuccessStatusCode);

        // The default allows 20 dream companies (it used to be 8), and not 21.
        Assert.True((await SaveAsync(user, new { skills = Skills(companies: 20) })).IsSuccessStatusCode);
        var tooMany = await SaveAsync(user, new { skills = Skills(companies: 21) });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Contains("at most 20 dream companies", await tooMany.Content.ReadAsStringAsync());

        // Raised: 21 now fits. Lowered: 3 is too many.
        Assert.True((await SetAsync(admin, dreamCompaniesMax: 50)).IsSuccessStatusCode);
        Assert.True((await SaveAsync(user, new { skills = Skills(companies: 21) })).IsSuccessStatusCode);
        Assert.True((await SetAsync(admin, dreamCompaniesMax: 2)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(user, new { skills = Skills(companies: 3) })).StatusCode);

        // Skills: a range of 2 to 4.
        Assert.True((await SetAsync(admin, skillsMin: 2, skillsMax: 4)).IsSuccessStatusCode);
        Assert.True((await SaveAsync(user, new { skills = Skills(skills: 2) })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(user, new { skills = Skills(skills: 5) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(user, new { skills = Skills(skills: 1) })).StatusCode);

        // Cities: one at most.
        Assert.True((await SetAsync(admin, locationsMax: 1)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(user, new { preferences = Preferences(["Pune", "Mumbai"]) })).StatusCode);
        Assert.True((await SaveAsync(user, new { preferences = Preferences(["Pune"]) })).IsSuccessStatusCode);
    }
}
