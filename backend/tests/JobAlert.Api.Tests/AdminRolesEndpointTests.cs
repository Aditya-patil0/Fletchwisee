using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminRolesEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/roles";

    private static object Body(string name = "Rust Engineer", string[]? keywords = null, bool? active = null, int? sort = null) =>
        new { name, titleKeywords = keywords ?? ["rust"], isActive = active, sortOrder = sort };

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    /// <summary>A company with one recent and one old job per title. Returns (recent id, old id) of the first title.</summary>
    private static async Task<(long Recent, long Old)> AddJobsAsync(ApiFactory api, params string[] titles)
    {
        await using var db = api.NewContext();
        var company = await db.Companies.FirstOrDefaultAsync() ?? db.Companies.Add(
            new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2 }).Entity;
        await db.SaveChangesAsync();
        var now = DateTimeOffset.UtcNow;
        var added = new List<Job>();
        foreach (var title in titles)
            foreach (var (age, tag) in new[] { (TimeSpan.FromHours(1), "new"), (TimeSpan.FromDays(10), "old") })
                added.Add(db.Jobs.Add(new Job
                {
                    CompanyId = company.Id, ExternalId = $"{title}-{tag}", Title = title, Url = "https://x/" + title.Replace(' ', '-') + tag,
                    FirstSeenAt = now - age, LastSeenAt = now,
                }).Entity);
        await db.SaveChangesAsync();
        return (added[0].Id, added[1].Id);
    }

    private static Task<List<long>> MatchesAsync(ApiFactory api, int roleId) => Task.Run(async () =>
    {
        await using var db = api.NewContext();
        return await db.JobRoleMatches.Where(m => m.RoleId == roleId).Select(m => m.JobId).OrderBy(x => x).ToListAsync();
    });

    [Fact]
    public async Task Only_admins_can_use_it()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
        var user = await api.SignedInClientAsync("asha");
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync(Url, Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PutAsJsonAsync(Url + "/1", Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsync(Url + "/1/backfill", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.DeleteAsync(Url + "/1")).StatusCode);
        await using var db = api.NewContext();
        Assert.Equal(11, await db.Roles.CountAsync()); // only the seeded ones
    }

    [Fact]
    public async Task The_list_has_the_seeded_roles_with_followers_and_recent_matches()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (recent, old) = await AddJobsAsync(api, "Backend Engineer");
        await using (var db = api.NewContext())
        {
            db.JobRoleMatches.AddRange(new JobRoleMatch { JobId = recent, RoleId = 1 }, new JobRoleMatch { JobId = old, RoleId = 1 });
            var owner = await db.Users.SingleAsync();
            db.UserRoles.Add(new UserRole { UserId = owner.Id, RoleId = 1, IsPrimary = true });
            await db.SaveChangesAsync();
        }

        var list = (await Json(await admin.GetAsync(Url))).EnumerateArray().ToList();

        Assert.Equal(11, list.Count);
        Assert.Equal("Software Engineer", list[0].GetProperty("name").GetString()); // by sort order
        Assert.Equal("Backend Engineer", list[1].GetProperty("name").GetString());
        Assert.Equal(1, list[1].GetProperty("followers").GetInt32());
        Assert.Equal(1, list[1].GetProperty("matchedLast24h").GetInt32()); // the 10-day-old job does not count
        Assert.Contains("backend", list[1].GetProperty("titleKeywords").EnumerateArray().Select(k => k.GetString()));
        Assert.Equal(0, list[0].GetProperty("followers").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Url + "/999")).StatusCode);
    }

    [Fact]
    public async Task Adding_a_role_cleans_the_keywords_makes_a_slug_and_matches_recent_jobs_only()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (recent, old) = await AddJobsAsync(api, "Rust Developer", "Pastry Chef");

        var response = await admin.PostAsJsonAsync(Url, Body("  Rust  Engineer! ", ["  Rust ", "RUST", "", "systems   programmer"]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await Json(response);
        var role = saved.GetProperty("role");
        Assert.Equal("Rust Engineer!", role.GetProperty("name").GetString());
        Assert.Equal("rust-engineer", role.GetProperty("slug").GetString());
        Assert.Equal(["rust", "systems programmer"], role.GetProperty("titleKeywords").EnumerateArray().Select(k => k.GetString()));
        Assert.True(role.GetProperty("isActive").GetBoolean());
        Assert.Equal(90, role.GetProperty("sortOrder").GetInt32()); // after the seeded 80
        Assert.Equal(1, saved.GetProperty("backfill").GetProperty("added").GetInt32());
        var id = role.GetProperty("id").GetInt32();
        Assert.Equal([recent], await MatchesAsync(api, id)); // not the old job, not the pastry chef
        await using var db = api.NewContext();
        var entry = await db.AuditLogs.SingleAsync();
        Assert.Equal("role.create", entry.Action);
        Assert.Equal(id.ToString(), entry.EntityId);
        Assert.NotEqual(old, recent);
    }

    [Fact]
    public async Task Changing_keywords_rebuilds_recent_matches_in_both_directions_and_leaves_old_jobs_alone()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (rustRecent, rustOld) = await AddJobsAsync(api, "Rust Developer");
        var (goRecent, _) = await AddJobsAsync(api, "Go Developer");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body("Systems", ["rust"])))).GetProperty("role").GetProperty("id").GetInt32();
        await using (var db = api.NewContext()) // the old job was matched when it was new
        {
            db.JobRoleMatches.Add(new JobRoleMatch { JobId = rustOld, RoleId = id });
            await db.SaveChangesAsync();
        }
        Assert.Equal(new[] { rustRecent, rustOld }.Order(), await MatchesAsync(api, id));

        var response = await admin.PutAsJsonAsync($"{Url}/{id}", Body("Systems", ["go developer"]));

        var backfill = (await Json(response)).GetProperty("backfill");
        Assert.Equal(1, backfill.GetProperty("removed").GetInt32());
        Assert.Equal(1, backfill.GetProperty("added").GetInt32());
        Assert.Equal(new[] { goRecent, rustOld }.Order(), await MatchesAsync(api, id)); // old match is untouched
        await using var db2 = api.NewContext();
        Assert.Equal(["role.create", "role.update"], await db2.AuditLogs.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync());
    }

    [Fact]
    public async Task Deactivating_removes_recent_matches_and_activating_brings_them_back_without_a_keyword_change()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (recent, _) = await AddJobsAsync(api, "Rust Developer");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body()))).GetProperty("role").GetProperty("id").GetInt32();
        Assert.Equal([recent], await MatchesAsync(api, id));

        var off = await Json(await admin.PutAsJsonAsync($"{Url}/{id}", Body(active: false)));
        Assert.False(off.GetProperty("role").GetProperty("isActive").GetBoolean());
        Assert.Empty(await MatchesAsync(api, id));

        await admin.PutAsJsonAsync($"{Url}/{id}", Body(active: true));
        Assert.Equal([recent], await MatchesAsync(api, id));

        // Same keywords and switch: nothing to rebuild.
        var same = await Json(await admin.PutAsJsonAsync($"{Url}/{id}", Body()));
        Assert.Equal(JsonValueKind.Null, same.GetProperty("backfill").ValueKind);
    }

    [Fact]
    public async Task The_backfill_button_repairs_missing_matches()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body()))).GetProperty("role").GetProperty("id").GetInt32();
        var (recent, _) = await AddJobsAsync(api, "Rust Developer"); // stored after the role, with no matches

        var response = await admin.PostAsync($"{Url}/{id}/backfill", null);

        Assert.Equal(1, (await Json(response)).GetProperty("backfill").GetProperty("added").GetInt32());
        Assert.Equal([recent], await MatchesAsync(api, id));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync(Url + "/999/backfill", null)).StatusCode);
    }

    [Fact]
    public async Task Invalid_input_is_refused_and_duplicate_names_clash_without_regard_to_case()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url, Body("", ["x"]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url, Body("X", []))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url, Body("X", [" ", ""]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url, Body("X", [new string('a', 101)]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url, Body("X", Enumerable.Range(0, 51).Select(i => "k" + i).ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(Url, Body("backend ENGINEER"))).StatusCode);
        // Editing a role to another role's name clashes; to its own name does not.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(Url + "/2", Body("Backend Engineer"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(Url + "/2", Body("Frontend Engineer", ["frontend"]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(Url + "/999", Body())).StatusCode);

        await using var db = api.NewContext();
        Assert.Equal(11, await db.Roles.CountAsync());
        Assert.Equal(["frontend"], (await db.Roles.SingleAsync(r => r.Id == 2)).TitleKeywords);
    }

    [Fact]
    public async Task A_taken_slug_gets_a_number_and_a_rename_keeps_the_slug()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");

        var first = await Json(await admin.PostAsJsonAsync(Url, Body("Backend Engineer!", ["x"])));
        Assert.Equal("backend-engineer-2", first.GetProperty("role").GetProperty("slug").GetString());
        var second = await Json(await admin.PostAsJsonAsync(Url, Body("Backend Engineer?", ["x"])));
        Assert.Equal("backend-engineer-3", second.GetProperty("role").GetProperty("slug").GetString());
        var renamed = await Json(await admin.PutAsJsonAsync(Url + "/1", Body("Server Engineer", ["backend"])));
        Assert.Equal("backend-engineer", renamed.GetProperty("role").GetProperty("slug").GetString());
    }

    [Fact]
    public async Task A_role_that_users_follow_cannot_be_deleted_but_a_free_one_can_with_its_matches()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var (recent, _) = await AddJobsAsync(api, "Rust Developer");
        var id = (await Json(await admin.PostAsJsonAsync(Url, Body()))).GetProperty("role").GetProperty("id").GetInt32();
        await using (var db = api.NewContext())
        {
            db.UserRoles.Add(new UserRole { UserId = (await db.Users.SingleAsync()).Id, RoleId = id });
            await db.SaveChangesAsync();
        }

        var refused = await admin.DeleteAsync($"{Url}/{id}");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("1 user follows", await refused.Content.ReadAsStringAsync());
        Assert.Equal([recent], await MatchesAsync(api, id));

        await using (var db = api.NewContext()) await db.UserRoles.ExecuteDeleteAsync();
        var deleted = await admin.DeleteAsync($"{Url}/{id}");

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Empty(await MatchesAsync(api, id));
        await using var db2 = api.NewContext();
        Assert.Equal(11, await db2.Roles.CountAsync());
        Assert.Contains("role.delete", await db2.AuditLogs.Select(a => a.Action).ToListAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{Url}/{id}")).StatusCode);
    }

    [Fact]
    public async Task The_list_needs_the_same_number_of_queries_however_many_roles_there_are()
    {
        var connectionString = await pg.CreateDatabaseAsync();
        await using var api = new ApiFactory(connectionString);
        var counter = new CommandCounter();
        await using var counted = api.Counting(connectionString, counter);
        var client = counted.CreateClient();
        await client.PostAsJsonAsync("/api/auth/google", new { credential = "owner" });
        await client.GetAsync(Url);
        counter.Count = 0;
        await client.GetAsync(Url);
        var few = counter.Count;

        await using (var db = api.NewContext())
        {
            db.Roles.AddRange(Enumerable.Range(0, 40).Select(i => new JobRole { Name = "R" + i, Slug = "r" + i, TitleKeywords = ["k"] }));
            await db.SaveChangesAsync();
        }
        counter.Count = 0;
        var many = await Json(await client.GetAsync(Url));

        Assert.Equal(51, many.GetArrayLength());
        Assert.Equal(few, counter.Count);
        Assert.Equal(4, few); // session, roles, followers, matches
    }
}
