using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Workers.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class AdminUsersEndpointTests(PostgresFixture pg)
{
    private const string Url = "/api/admin/users";

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await Json(response)).GetProperty("title").GetString();

    /// <summary>Adds a user straight to the database, as signing up would, with the given changes.</summary>
    private static async Task<User> AddUserAsync(ApiFactory api, string name, Action<User>? change = null, short plan = 1)
    {
        await using var db = api.NewContext();
        var user = new User
        {
            GoogleSub = "sub-" + name, Email = $"{name.ToLower()}@example.com", FullName = name, PlanId = plan,
            OnboardingCompleted = true,
        };
        change?.Invoke(user);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task AddEmailAsync(ApiFactory api, Guid userId, string status, int daysAgo, string slot = "morning")
    {
        await using var db = api.NewContext();
        db.EmailDeliveries.Add(new EmailDelivery
        {
            UserId = userId, SlotType = slot, LocalDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-daysAgo)), PlanCode = "free",
            Status = status, JobCount = 4, TotalMatches = 9, QueuedAt = DateTimeOffset.UtcNow.AddDays(-daysAgo),
            Error = status == "failed" ? "Mailbox unavailable" : null,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<List<string>> NamesAsync(HttpClient client, string query) =>
        (await Json(await client.GetAsync($"{Url}?{query}"))).GetProperty("items").EnumerateArray()
            .Select(u => u.GetProperty("fullName").GetString()!).ToList();

    [Fact]
    public async Task Only_admins_can_use_it()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Url)).StatusCode);
        var user = await api.SignedInClientAsync("asha");
        await using (var db = api.NewContext())
        {
            var id = (await db.Users.SingleAsync()).Id;
            Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"{Url}/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.PutAsJsonAsync($"{Url}/{id}", new { isAdmin = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/admin/activity")).StatusCode);
        }
        await using var check = api.NewContext();
        Assert.Equal("user", (await check.Users.SingleAsync()).Role);
    }

    [Fact]
    public async Task Lists_users_newest_first_with_their_status_and_filters_them()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var ravi = await AddUserAsync(api, "Ravi", plan: 2);
        await AddUserAsync(api, "Meera", u => u.OnboardingCompleted = false);
        await AddUserAsync(api, "Vikram", u => u.UnsubscribedAt = DateTimeOffset.UtcNow);
        await AddUserAsync(api, "Sneha_x", u => u.IsActive = false);
        await AddEmailAsync(api, ravi.Id, "failed", 1);
        var neha = await AddUserAsync(api, "Neha");
        await AddEmailAsync(api, neha.Id, "failed", 20); // too old to count
        await using (var db = api.NewContext())
        {
            db.UserRoles.Add(new UserRole { UserId = ravi.Id, RoleId = 1, IsPrimary = true });
            await db.SaveChangesAsync();
        }

        var page = await Json(await admin.GetAsync($"{Url}?pageSize=3"));
        Assert.Equal(6, page.GetProperty("total").GetInt32());
        var first = page.GetProperty("items")[0];
        Assert.Equal("Neha", first.GetProperty("fullName").GetString());
        Assert.Equal(0, first.GetProperty("failedEmails").GetInt32());

        var row = (await Json(await admin.GetAsync($"{Url}?search=ravi"))).GetProperty("items").EnumerateArray().Single();
        Assert.Equal(("pro", "active", "Backend Engineer", 1, true),
            (row.GetProperty("plan").GetString(), row.GetProperty("status").GetString(), row.GetProperty("primaryRole").GetString(),
             row.GetProperty("failedEmails").GetInt32(), row.GetProperty("usesGoogle").GetBoolean()));

        Assert.Equal(["Ravi"], await NamesAsync(admin, "plan=pro"));
        Assert.Equal(["Meera", "Owner"], await NamesAsync(admin, "status=onboarding")); // the owner has not finished either
        Assert.Equal(["Vikram"], await NamesAsync(admin, "status=unsubscribed"));
        Assert.Equal(["Sneha_x"], await NamesAsync(admin, "status=disabled"));
        Assert.Equal(["Ravi"], await NamesAsync(admin, "failedEmail=true"));
        Assert.Equal(["Owner"], await NamesAsync(admin, "admin=true"));
        Assert.Equal(["Sneha_x"], await NamesAsync(admin, "search=a_x")); // "_" is a letter here, not a wildcard
        Assert.Equal(["Meera"], await NamesAsync(admin, "search=MEERA@"));
    }

    [Fact]
    public async Task The_list_needs_the_same_queries_however_many_users_there_are()
    {
        var connectionString = await pg.CreateDatabaseAsync();
        await using var api = new ApiFactory(connectionString);
        var counter = new CommandCounter();
        await using var counted = api.Counting(connectionString, counter);
        var client = counted.CreateClient();
        await client.PostAsJsonAsync("/api/auth/google", new { credential = "owner" });

        counter.Count = 0;
        await client.GetAsync(Url);
        var few = counter.Count;
        for (var i = 0; i < 30; i++)
        {
            var user = await AddUserAsync(api, "User" + i);
            await AddEmailAsync(api, user.Id, "failed", 1);
        }
        counter.Count = 0;
        await client.GetAsync(Url);

        Assert.Equal(few, counter.Count);
        Assert.Equal(3, counter.Count); // the session, the count and the page
    }

    [Fact]
    public async Task Details_show_preferences_alert_times_and_recent_emails_but_never_the_phone()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var ravi = await AddUserAsync(api, "Ravi", u =>
        {
            u.City = "Pune";
            u.PhoneEncrypted = "secret-cipher-text";
        });
        await using (var db = api.NewContext())
        {
            db.UserPreferences.Add(new UserPreferences
            {
                UserId = ravi.Id, WorkModes = ["hybrid"], PreferredLocations = ["Pune, Maharashtra"], Skills = ["Go"], Experience = "1–3 yrs",
            });
            db.UserRoles.AddRange(new UserRole { UserId = ravi.Id, RoleId = 3 }, new UserRole { UserId = ravi.Id, RoleId = 2, IsPrimary = true });
            db.UserCompanyTypes.Add(new UserCompanyType { UserId = ravi.Id, CompanyTypeId = 4 });
            db.NotificationSchedules.AddRange(
                new NotificationSchedule { UserId = ravi.Id, SlotType = "evening", LocalTime = new TimeOnly(18, 30), IsEnabled = false },
                new NotificationSchedule { UserId = ravi.Id, SlotType = "morning", LocalTime = new TimeOnly(7, 30) });
            await db.SaveChangesAsync();
        }
        for (var day = 0; day < 12; day++) await AddEmailAsync(api, ravi.Id, day == 1 ? "failed" : "sent", day, day % 2 == 0 ? "morning" : "evening");

        var response = await admin.GetAsync($"{Url}/{ravi.Id}");
        var text = await response.Content.ReadAsStringAsync();
        var details = JsonDocument.Parse(text).RootElement;

        Assert.DoesNotContain("secret-cipher-text", text);
        Assert.DoesNotContain("phone", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Pune", details.GetProperty("city").GetString());
        Assert.Equal(["Frontend Engineer", "Full Stack Engineer"], details.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(["GCC"], details.GetProperty("companyTypes").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("1–3 yrs", details.GetProperty("experience").GetString());
        var slots = details.GetProperty("slots").EnumerateArray().ToList();
        Assert.Equal(["morning", "evening"], slots.Select(s => s.GetProperty("slot").GetString()));
        Assert.False(slots[1].GetProperty("isEnabled").GetBoolean());
        var emails = details.GetProperty("recentEmails").EnumerateArray().ToList();
        Assert.Equal(10, emails.Count);
        Assert.Equal("Mailbox unavailable", emails[1].GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Url}/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task A_smaller_plan_switches_off_the_later_alert_times()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var ravi = await AddUserAsync(api, "Ravi", plan: 2);
        await using (var db = api.NewContext())
        {
            db.NotificationSchedules.AddRange(
                new NotificationSchedule { UserId = ravi.Id, SlotType = "evening", LocalTime = new TimeOnly(18, 30), Status = "pending", NextRunAt = DateTimeOffset.UtcNow.AddHours(2) },
                new NotificationSchedule { UserId = ravi.Id, SlotType = "afternoon", LocalTime = new TimeOnly(13, 30) },
                new NotificationSchedule { UserId = ravi.Id, SlotType = "morning", LocalTime = new TimeOnly(7, 30) });
            await db.SaveChangesAsync();
        }

        var details = await Json(await admin.PutAsJsonAsync($"{Url}/{ravi.Id}", new { plan = "free" }));

        Assert.Equal("free", details.GetProperty("user").GetProperty("plan").GetString());
        await using (var db = api.NewContext())
        {
            var slots = await db.NotificationSchedules.Where(s => s.UserId == ravi.Id).ToDictionaryAsync(s => s.SlotType);
            Assert.True(slots["morning"].IsEnabled);
            Assert.False(slots["afternoon"].IsEnabled);
            Assert.Equal((false, "idle", (DateTimeOffset?)null), (slots["evening"].IsEnabled, slots["evening"].Status, slots["evening"].NextRunAt));
            var log = await db.AuditLogs.SingleAsync();
            Assert.Equal(("user.plan", ravi.Id.ToString()), (log.Action, log.EntityId));
            Assert.Equal("pro", JsonDocument.Parse(log.BeforeJson!).RootElement.GetProperty("plan").GetString());
        }

        // A bigger plan switches nothing on by itself.
        await admin.PutAsJsonAsync($"{Url}/{ravi.Id}", new { plan = "premium" });
        await using var after = api.NewContext();
        Assert.Equal(1, await after.NotificationSchedules.CountAsync(s => s.UserId == ravi.Id && s.IsEnabled));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Url}/{ravi.Id}", new { plan = "gold" })).StatusCode);
    }

    [Fact]
    public async Task Admin_access_and_disabling_work_at_once()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var asha = await api.SignedInClientAsync("asha");
        Guid ashaId;
        await using (var db = api.NewContext()) ashaId = (await db.Users.SingleAsync(u => u.Email == "asha@example.com")).Id;

        Assert.Equal(HttpStatusCode.Forbidden, (await asha.GetAsync(Url)).StatusCode);
        await api.UnlockAsync("owner", OtpPurposes.AdminGrant, OtpPurposes.AdminRemove, OtpPurposes.UserDisable);
        await admin.PutAsJsonAsync($"{Url}/{ashaId}", new { isAdmin = true });
        Assert.Equal(HttpStatusCode.OK, (await asha.GetAsync(Url)).StatusCode);
        await admin.PutAsJsonAsync($"{Url}/{ashaId}", new { isAdmin = false });
        Assert.Equal(HttpStatusCode.Forbidden, (await asha.GetAsync(Url)).StatusCode);

        var disabled = await Json(await admin.PutAsJsonAsync($"{Url}/{ashaId}", new { isActive = false }));
        Assert.Equal("disabled", disabled.GetProperty("user").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await asha.GetAsync("/api/dashboard")).StatusCode);
        var signIn = await api.CreateClient().PostAsJsonAsync("/api/auth/google", new { credential = "asha" });
        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);

        await admin.PutAsJsonAsync($"{Url}/{ashaId}", new { isActive = true });
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().PostAsJsonAsync("/api/auth/google", new { credential = "asha" })).StatusCode);

        await using var check = api.NewContext();
        Assert.Equal(["user.admin-grant", "user.admin-revoke", "user.disable", "user.enable"],
            await check.AuditLogs.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync());
    }

    [Fact]
    public async Task Refuses_changes_that_lock_out_an_admin_or_do_nothing()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        Guid ownerId;
        await using (var db = api.NewContext()) ownerId = (await db.Users.SingleAsync()).Id;

        var self = await admin.PutAsJsonAsync($"{Url}/{ownerId}", new { isActive = false });
        Assert.Equal(HttpStatusCode.BadRequest, self.StatusCode);
        Assert.StartsWith("You cannot remove your own admin access", await TitleAsync(self));

        // Another admin from Admin:Emails would get the role back at their next sign-in.
        api.Accounts["someone"] = new("sub-someone", "someone@example.com", "Someone", null);
        await api.SignedInClientAsync("someone");
        Guid someoneId;
        await using (var db = api.NewContext()) someoneId = (await db.Users.SingleAsync(u => u.Email == "someone@example.com")).Id;
        var listed = await admin.PutAsJsonAsync($"{Url}/{someoneId}", new { isAdmin = false });
        Assert.Equal(HttpStatusCode.Conflict, listed.StatusCode);
        Assert.Contains("Admin__Emails", await TitleAsync(listed));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Url}/{someoneId}", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"{Url}/{Guid.NewGuid()}", new { plan = "pro" })).StatusCode);
        await using var check = api.NewContext();
        Assert.False(await check.AuditLogs.AnyAsync());
    }

    [Fact]
    public async Task The_activity_log_names_what_changed_and_keeps_the_snapshots()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var company = await Json(await admin.PostAsJsonAsync("/api/admin/companies", new { name = "Stripe", slug = "stripe", companyTypeId = 2 }));
        await admin.PutAsJsonAsync("/api/admin/roles/8", new { name = "QA Engineer", titleKeywords = new[] { "qa", "tester" } });
        var ravi = await AddUserAsync(api, "Ravi");
        await admin.PutAsJsonAsync($"{Url}/{ravi.Id}", new { plan = "pro" });
        await admin.DeleteAsync($"/api/admin/companies/{company.GetProperty("id").GetInt32()}?confirm=true");

        var log = await Json(await admin.GetAsync("/api/admin/activity"));

        Assert.Equal(4, log.GetProperty("total").GetInt32());
        var entries = log.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["company.delete", "user.plan", "role.update", "company.create"], entries.Select(e => e.GetProperty("action").GetString()));
        Assert.Equal(["Stripe", "Ravi", "QA Engineer", "Stripe"], entries.Select(e => e.GetProperty("entityName").GetString()));
        Assert.Equal("Owner", entries[0].GetProperty("actor").GetString());
        Assert.Equal("pro", entries[1].GetProperty("after").GetProperty("plan").GetString());
        Assert.Equal(JsonValueKind.Null, entries[3].GetProperty("before").ValueKind);

        var users = await Json(await admin.GetAsync("/api/admin/activity?entityType=user"));
        Assert.Equal(1, users.GetProperty("total").GetInt32());
        var second = await Json(await admin.GetAsync("/api/admin/activity?page=2&pageSize=3"));
        Assert.Equal("company.create", second.GetProperty("items")[0].GetProperty("action").GetString());

        // The health report shows the same lines, without the snapshots.
        var recent = (await Json(await admin.GetAsync("/api/admin/health"))).GetProperty("recentActivity")[0];
        Assert.Equal("Stripe", recent.GetProperty("entityName").GetString());
        Assert.Equal(JsonValueKind.Null, recent.GetProperty("after").ValueKind);
    }

    [Fact]
    public async Task Downloads_every_user_as_excel_only_after_the_emailed_code_and_logs_it_without_the_data()
    {
        await using var api = new ApiFactory(await pg.CreateDatabaseAsync());
        var admin = await api.SignedInClientAsync("owner");
        var phones = api.Services.GetRequiredService<JobAlert.Api.Profile.PhoneProtector>();
        var id = Guid.NewGuid();
        await AddUserAsync(api, "Ravi", u =>
        {
            u.Id = id;
            u.PhoneEncrypted = phones.Protect("9876543210", id);
            u.PhoneCountry = "IN";
            u.UnsubscribedAt = DateTimeOffset.UtcNow;
            u.UnsubscribeReason = LeaveReasons.FoundJob;
            u.UnsubscribeNote = "=HYPERLINK(\"x\") thanks";
        });
        const string url = $"{Url}/export?columns=mobile,unsubscribe,feedback";

        var locked = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, locked.StatusCode);
        Assert.Equal("otp_required", (await Json(locked)).GetProperty("code").GetString());

        await api.UnlockAsync("owner", OtpPurposes.UserDisable);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(url)).StatusCode);

        await api.UnlockAsync("owner", OtpPurposes.UsersExport);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Url}/export?columns=passwords")).StatusCode);
        var response = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JobAlert.Api.Admin.XlsxWriter.ContentType, response.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("fletchwisee-users-", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        using var zip = new System.IO.Compression.ZipArchive(await response.Content.ReadAsStreamAsync());
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = await reader.ReadToEndAsync();
        foreach (var text in new[] { "Mobile", "Why", "Feedback", "ravi@example.com", "IN 9876543210", "Found a job" })
            Assert.Contains(text, sheet);
        Assert.Contains("t=\"inlineStr\"", sheet); // every cell is text, so the note is not a formula
        Assert.DoesNotContain("<f>", sheet);
        Assert.DoesNotContain("Plan", sheet); // a group that was not chosen

        await using var db = api.NewContext();
        var entry = await db.AuditLogs.SingleAsync(a => a.Action == "users.export");
        Assert.Contains("\"rows\":", entry.AfterJson);
        Assert.DoesNotContain("9876543210", entry.AfterJson);
        Assert.DoesNotContain("ravi@example.com", entry.AfterJson);
    }
}
