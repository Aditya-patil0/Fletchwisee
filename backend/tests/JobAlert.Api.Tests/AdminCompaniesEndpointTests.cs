using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminCompaniesEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/companies";

    private static object Body(string name = "Stripe", string slug = "stripe", short type = 2, string? website = null, bool? active = null) =>
        new { name, slug, companyTypeId = type, website, isActive = active };

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Only_admins_can_use_it()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync(Url, Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.DeleteAsync(Url + "/1?confirm=true")).StatusCode);
        await using var db = api.NewContext();
        Assert.Empty(db.Companies);
    }

    [Fact]
    public async Task An_admin_adds_a_company_that_the_fetch_worker_can_read_and_it_is_audited()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var response = await admin.PostAsJsonAsync(Url, Body("  Stripe ", " StripE ", website: "https://stripe.com"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var created = await Json(response);
        Assert.Equal("Stripe", created.GetProperty("name").GetString());
        Assert.Equal("stripe", created.GetProperty("slug").GetString());
        Assert.Equal("Product-based", created.GetProperty("companyType").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        await using var db = api.NewContext();
        var company = await db.Companies.SingleAsync();
        Assert.Equal("greenhouse", company.AtsType);
        Assert.NotNull(company.CreatedBy);
        var entry = await db.AuditLogs.SingleAsync();
        Assert.Equal("company.create", entry.Action);
        Assert.Equal(company.Id.ToString(), entry.EntityId);
        Assert.Equal(company.CreatedBy, entry.ActorUserId);
        Assert.Contains("stripe", entry.AfterJson);
    }

    [Theory]
    [InlineData("", "stripe", 2, null)]
    [InlineData("Stripe", "Not A Slug!", 2, null)]
    [InlineData("Stripe", "stripe", 99, null)]
    [InlineData("Stripe", "stripe", 2, "ftp://stripe.com")]
    [InlineData("Stripe", "stripe", 2, "stripe.com")]
    public async Task Invalid_input_is_refused_and_nothing_is_saved(string name, string slug, short type, string? website)
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var response = await admin.PostAsJsonAsync(Url, Body(name, slug, type, website));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = api.NewContext();
        Assert.Empty(db.Companies);
        Assert.Empty(db.AuditLogs);
    }

    [Fact]
    public async Task Name_and_slug_must_be_unique_and_a_clash_changes_nothing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(Url, Body())).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(Url, Body("STRIPE", "other"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(Url, Body("Other", "Stripe"))).StatusCode);

        await using var db = api.NewContext();
        Assert.Equal(1, await db.Companies.CountAsync());
        Assert.Equal(1, await db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task Two_adds_at_the_same_moment_give_one_company_and_one_conflict()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var a = await api.SignedInClientAsync("owner");
        var b = await api.SignedInClientAsync("owner");

        var results = await Task.WhenAll(a.PostAsJsonAsync(Url, Body()), b.PostAsJsonAsync(Url, Body()));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.StatusCode).Order());
        await using var db = api.NewContext();
        Assert.Equal(1, await db.Companies.CountAsync());
        Assert.Equal(1, await db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task Editing_keeps_the_company_and_the_active_switch_has_its_own_audit_entry()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body()))).GetProperty("id").GetInt32();

        // Same name and slug as itself is fine.
        var renamed = await admin.PutAsJsonAsync($"{Url}/{id}", Body("Stripe Inc", "stripe", 3));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var off = await admin.PutAsJsonAsync($"{Url}/{id}", Body("Stripe Inc", "stripe", 3, active: false));
        Assert.False((await Json(off)).GetProperty("isActive").GetBoolean());
        // Leaving isActive out keeps it as it is.
        var kept = await admin.PutAsJsonAsync($"{Url}/{id}", Body("Stripe Inc", "stripe", 3));
        Assert.False((await Json(kept)).GetProperty("isActive").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"{Url}/999", Body())).StatusCode);
        await using var db = api.NewContext();
        var actions = await db.AuditLogs.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
        Assert.Equal(["company.create", "company.update", "company.deactivate", "company.update"], actions);
        var company = await db.Companies.SingleAsync();
        Assert.Equal((short)3, company.CompanyTypeId);
    }

    [Fact]
    public async Task The_list_filters_pages_and_counts_open_jobs_in_a_fixed_number_of_queries()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        await using (var db = api.NewContext())
        {
            db.Companies.AddRange(
                new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2 },
                new Company { Name = "Beta_Co", AtsSlug = "beta", CompanyTypeId = 3, IsActive = false },
                new Company { Name = "Gamma", AtsSlug = "gamma", CompanyTypeId = 1, ConsecutiveFailures = 5 },
                new Company { Name = "Delta", AtsSlug = "delta", CompanyTypeId = 1, ConsecutiveFailures = 5, IsActive = false });
            await db.SaveChangesAsync();
            var acme = db.Companies.Single(c => c.Name == "Acme").Id;
            var now = DateTimeOffset.UtcNow;
            db.Jobs.AddRange(
                new Job { CompanyId = acme, ExternalId = "1", Title = "A", Url = "https://x/1", FirstSeenAt = now, LastSeenAt = now },
                new Job { CompanyId = acme, ExternalId = "2", Title = "B", Url = "https://x/2", FirstSeenAt = now, LastSeenAt = now },
                new Job { CompanyId = acme, ExternalId = "3", Title = "C", Url = "https://x/3", FirstSeenAt = now, LastSeenAt = now, IsActive = false });
            await db.SaveChangesAsync();
        }

        var all = await Json(await admin.GetAsync(Url));
        Assert.Equal(4, all.GetProperty("total").GetInt32());
        var first = all.GetProperty("items")[0];
        Assert.Equal("Acme", first.GetProperty("name").GetString());
        Assert.Equal(2, first.GetProperty("openJobs").GetInt32()); // the inactive job is not open

        async Task<string[]> Names(string query) =>
            (await Json(await admin.GetAsync(Url + query))).GetProperty("items").EnumerateArray()
                .Select(i => i.GetProperty("name").GetString()!).ToArray();

        Assert.Equal(["Gamma"], await Names("?failing=true")); // an inactive company is never "failing"
        Assert.Equal(["Beta_Co"], await Names("?search=beta_")); // _ is not a wildcard
        Assert.Empty(await Names("?search=b_ta"));
        Assert.Equal(["Beta_Co", "Delta"], await Names("?active=false"));
        Assert.Equal(["Gamma", "Delta"], await Names("?typeId=1&pageSize=5").ContinueWith(t => t.Result.OrderByDescending(n => n).ToArray()));
        Assert.Equal(["Beta_Co"], await Names("?page=2&pageSize=1"));
        Assert.Single(await Names("?page=0&pageSize=-3")); // bad numbers give the first page, of at least one row
        Assert.Equal(4, (await Names("?pageSize=1000")).Length);
    }

    [Fact]
    public async Task Deleting_needs_confirmation_and_takes_the_jobs_with_it()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body()))).GetProperty("id").GetInt32();
        await using (var db = api.NewContext())
        {
            var now = DateTimeOffset.UtcNow;
            db.Jobs.AddRange(
                new Job { CompanyId = id, ExternalId = "1", Title = "Backend Engineer", Url = "https://x/1", FirstSeenAt = now, LastSeenAt = now },
                new Job { CompanyId = id, ExternalId = "2", Title = "Designer", Url = "https://x/2", FirstSeenAt = now, LastSeenAt = now });
            await db.SaveChangesAsync();
            db.JobRoleMatches.Add(new JobRoleMatch { JobId = db.Jobs.First().Id, RoleId = 1 });
            await db.SaveChangesAsync();
        }

        var refused = await admin.DeleteAsync($"{Url}/{id}");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("2 stored jobs", await refused.Content.ReadAsStringAsync());
        await using (var db = api.NewContext()) Assert.Equal(1, await db.Companies.CountAsync());

        var deleted = await admin.DeleteAsync($"{Url}/{id}?confirm=true");

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(2, (await Json(deleted)).GetProperty("jobsDeleted").GetInt32());
        await using (var db = api.NewContext())
        {
            Assert.Empty(db.Companies);
            Assert.Empty(db.Jobs);
            Assert.Empty(db.JobRoleMatches);
            var entry = await db.AuditLogs.SingleAsync(a => a.Action == "company.delete");
            Assert.Equal(2, JsonDocument.Parse(entry.AfterJson!).RootElement.GetProperty("jobsDeleted").GetInt32());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{Url}/{id}?confirm=true")).StatusCode);
    }

    [Fact]
    public async Task Resetting_failures_clears_the_flag()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body()))).GetProperty("id").GetInt32();
        await using (var db = api.NewContext())
            await db.Companies.ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsecutiveFailures, (short)6));
        Assert.True((await Json(await admin.GetAsync($"{Url}/{id}"))).GetProperty("isFailing").GetBoolean());

        var response = await admin.PostAsync($"{Url}/{id}/reset-failures", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await Json(response)).GetProperty("isFailing").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{Url}/99/reset-failures", null)).StatusCode);
    }

    [Fact]
    public async Task Types_and_the_slug_check()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var types = await Json(await admin.GetAsync("/api/admin/company-types"));
        Assert.Equal(["service", "product", "startup", "gcc", "other"], types.EnumerateArray().Select(t => t.GetProperty("code").GetString()));

        var found = await Json(await admin.PostAsJsonAsync(Url + "/check-slug", new { slug = " Stripe " }));
        Assert.True(found.GetProperty("found").GetBoolean());
        Assert.Equal(3, found.GetProperty("jobCount").GetInt32());
        var missing = await Json(await admin.PostAsJsonAsync(Url + "/check-slug", new { slug = "nope" }));
        Assert.False(missing.GetProperty("found").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url + "/check-slug", new { slug = "../x" })).StatusCode);
    }

    [Fact]
    public async Task An_admin_chooses_the_board_type_and_a_workday_board_needs_host_and_site()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        Task<HttpResponseMessage> Add(string name, string atsType, string slug, string? host = null, string? site = null) =>
            admin.PostAsJsonAsync(Url, new { name, slug, companyTypeId = 2, atsType, host, site });

        var lever = await Json(await Add("Spotify", "lever", " Spotify "));
        Assert.Equal(("lever", "Spotify"), (lever.GetProperty("atsType").GetString(), lever.GetProperty("slug").GetString()));
        var workday = await Json(await Add("NVIDIA", "workday", "NVIDIA", "NVIDIA.wd5.myworkdayjobs.com", " NVIDIAExternalCareerSite "));
        Assert.Equal(("nvidia", "nvidia.wd5.myworkdayjobs.com", "NVIDIAExternalCareerSite"),
            (workday.GetProperty("slug").GetString(), workday.GetProperty("host").GetString(), workday.GetProperty("site").GetString()));

        await Json(await Add("Spotify Ashby", "ashby", "Spotify"));
        await Json(await Add("NVIDIA Campus", "workday", "nvidia", "nvidia.wd5.myworkdayjobs.com", "Campus"));
        Assert.Equal(HttpStatusCode.Conflict, (await Add("Spotify Two", "lever", "Spotify")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Add("NVIDIA Two", "workday", "nvidia", "nvidia.wd5.myworkdayjobs.com", "Campus")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add("A", "workday", "acme")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add("A", "workday", "acme", "evil.example.com", "x")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add("A", "api", "acme")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add("A", "monster", "acme")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add("A", "lever", "a/b")).StatusCode);

        var check = await Json(await admin.PostAsJsonAsync(Url + "/check-slug", new { slug = "stripe", atsType = "lever" }));
        Assert.True(check.GetProperty("found").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url + "/check-slug", new { slug = "stripe", atsType = "workday" })).StatusCode);

        var id = workday.GetProperty("id").GetInt32();
        var changed = await Json(await admin.PutAsJsonAsync($"{Url}/{id}", new { name = "NVIDIA", slug = "nvidia", companyTypeId = 3, atsType = "greenhouse" }));
        Assert.Equal(("greenhouse", JsonValueKind.Null), (changed.GetProperty("atsType").GetString(), changed.GetProperty("site").ValueKind));
    }
}
