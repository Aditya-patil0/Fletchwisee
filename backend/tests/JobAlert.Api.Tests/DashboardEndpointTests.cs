using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

[Collection(PostgresCollection.Name)]
public class DashboardEndpointTests(PostgresFixture pg)
{
    private const int Backend = 1, Frontend = 2; // seeded roles
    private const string Photo = "data:image/jpeg;base64,/9j/4AAQ";

    private static readonly object Profile = new
    {
        fullName = "Asha Iyer", phone = "+919000000000", phoneCountry = "IN", phoneOnWhatsApp = true,
        city = "Pune, Maharashtra", linkedinUrl = "asha-iyer", photo = Photo,
    };

    private static readonly object Skills = new
    {
        skills = new[] { "C#", "SQL", "Docker" }, experience = "3–5 yrs", companyTypes = new[] { "product", "gcc" },
        dreamCompanies = new[] { "Google" }, qualification = "B.Tech / B.E.",
    };

    private static object Preferences(string[]? workModes = null, string[]? locations = null, string? secondary = "Frontend Engineer") =>
        new { primaryRole = "Backend Engineer", secondaryRole = secondary, workModes = workModes ?? ["remote", "hybrid"], locations = locations ?? ["Pune, Maharashtra"] };

    private async Task<ApiFactory> NewApiAsync() => new(await pg.CreateDatabaseAsync());

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, object details) =>
        client.PutAsJsonAsync("/api/me/details", details);

    private static Task<JsonElement> GetAsync(HttpClient client) => client.GetFromJsonAsync<JsonElement>("/api/dashboard");

    /// <summary>A signed-in user who finished onboarding.</summary>
    private static async Task<HttpClient> OnboardedClientAsync(ApiFactory api, string account = "asha")
    {
        var client = await api.SignedInClientAsync(account);
        var saved = await SaveAsync(client, new { profile = Profile, preferences = Preferences(), skills = Skills, alertSlots = new[] { "morning" } });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        return client;
    }

    /// <summary>Adds a job and returns its id. By default one that matches <see cref="OnboardedClientAsync"/>.</summary>
    private static async Task<long> AddJobAsync(
        AppDbContext db, string title, string workMode = "hybrid", string? location = "Pune, India", short companyType = 2,
        int role = Backend, double daysOld = 1, bool active = true, string[]? countries = null)
    {
        var company = await db.Companies.FirstOrDefaultAsync(c => c.CompanyTypeId == companyType);
        if (company is null)
        {
            db.Companies.Add(company = new Company { Name = $"Company {companyType}", AtsSlug = $"c{companyType}", CompanyTypeId = companyType });
            await db.SaveChangesAsync();
        }
        var job = new Job
        {
            CompanyId = company.Id, ExternalId = Guid.NewGuid().ToString("N"), Title = title, Location = location, WorkMode = workMode, RemoteCountries = countries ?? [],
            Url = "https://jobs.example.com/1", DescriptionText = new string('x', 5000), IsActive = active,
            FirstSeenAt = DateTimeOffset.UtcNow.AddDays(-daysOld),
        };
        db.Jobs.Add(job);
        await db.SaveChangesAsync();
        db.JobRoleMatches.Add(new JobRoleMatch { JobId = job.Id, RoleId = role });
        await db.SaveChangesAsync();
        return job.Id;
    }

    private static string[] Titles(JsonElement dashboard, string list = "jobs") =>
        dashboard.GetProperty(list).EnumerateArray().Select(j => j.GetProperty("title").GetString()!).ToArray();

    [Fact]
    public async Task Needs_a_session()
    {
        await using var api = await NewApiAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/dashboard")).StatusCode);
    }

    [Fact]
    public async Task A_new_user_gets_the_roles_and_nothing_else()
    {
        await using var api = await NewApiAsync();
        var dashboard = await GetAsync(await api.SignedInClientAsync("asha"));

        Assert.Equal("asha@example.com", dashboard.GetProperty("user").GetProperty("email").GetString());
        foreach (var part in new[] { "profile", "preferences", "skills" })
            Assert.Equal(JsonValueKind.Null, dashboard.GetProperty(part).ValueKind);
        Assert.Equal(11, dashboard.GetProperty("roles").GetArrayLength());
        Assert.Empty(Titles(dashboard));
    }

    [Fact]
    public async Task Saves_each_step_and_completes_onboarding_with_the_last()
    {
        await using var api = await NewApiAsync();
        var client = await api.SignedInClientAsync("asha");

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, new { alertSlots = new[] { "morning" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, new { profile = Profile })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, new { preferences = Preferences() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, new { skills = Skills })).StatusCode);
        var done = await SaveAsync(client, new { alertSlots = new[] { "morning" } });
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);

        // The answer to a save and a later load are the same.
        var dashboard = await GetAsync(client);
        Assert.Equal(dashboard.GetRawText(), await done.Content.ReadAsStringAsync());
        Assert.True(dashboard.GetProperty("user").GetProperty("onboardingCompleted").GetBoolean());
        var profile = dashboard.GetProperty("profile");
        Assert.Equal("Asha Iyer", profile.GetProperty("fullName").GetString());
        Assert.Equal("+919000000000", profile.GetProperty("phone").GetString());
        Assert.Equal(Photo, profile.GetProperty("photo").GetString());
        Assert.Equal("Backend Engineer", dashboard.GetProperty("preferences").GetProperty("primaryRole").GetString());
        Assert.Equal("Frontend Engineer", dashboard.GetProperty("preferences").GetProperty("secondaryRole").GetString());
        Assert.Equal("3–5 yrs", dashboard.GetProperty("skills").GetProperty("experience").GetString());
        Assert.Equal(["product", "gcc"], dashboard.GetProperty("skills").GetProperty("companyTypes").EnumerateArray().Select(t => t.GetString()!));

        await using var db = api.NewContext();
        var user = await db.Users.SingleAsync();
        Assert.DoesNotContain("9000000000", user.PhoneEncrypted);
        Assert.Equal((short)3, (await db.UserPreferences.SingleAsync()).ExperienceYears);
        var slot = await db.NotificationSchedules.SingleAsync();
        Assert.Equal(("morning", new TimeOnly(7, 30), true, "idle"), (slot.SlotType, slot.LocalTime, slot.IsEnabled, slot.Status));
    }

    [Fact]
    public async Task Gives_the_plans_from_the_plans_table()
    {
        await using var api = await NewApiAsync();
        var client = await api.SignedInClientAsync("asha");
        static string Plans(JsonElement d) => string.Join(" | ", d.GetProperty("billing").GetProperty("plans").EnumerateArray().Select(p =>
            $"{p.GetProperty("code").GetString()} {p.GetProperty("priceInr").GetInt32()} {p.GetProperty("alertsPerDay").GetInt32()} " +
            $"{(p.GetProperty("jobsPerEmail").ValueKind == JsonValueKind.Null ? "all" : p.GetProperty("jobsPerEmail").GetInt32().ToString())} {p.GetProperty("onDemand").GetBoolean()}"));

        Assert.Equal("free 0 1 3 False | pro 399 3 all False | premium 799 3 all True", Plans(await GetAsync(client)));

        // A price changed in the table is what the app shows next.
        await using (var db = api.NewContext())
            await db.Plans.Where(p => p.Code == "pro").ExecuteUpdateAsync(s => s.SetProperty(p => p.PriceInr, 449));
        Assert.StartsWith("free 0 1 3 False | pro 449 ", Plans(await GetAsync(client)));
    }

    [Fact]
    public async Task A_paid_plan_chooses_up_to_three_alert_times()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);
        static string[] Slots(JsonElement d) => d.GetProperty("alertSlots").EnumerateArray().Select(s => s.GetString()!).ToArray();
        Assert.Equal(["morning"], Slots(await GetAsync(client)));

        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.PlanId, (short)2)); // Pro
        var saved = await SaveAsync(client, new { alertSlots = new[] { "evening", "morning", "afternoon" } });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        Assert.Equal(["morning", "afternoon", "evening"], Slots(await GetAsync(client)));

        // The morning email is waiting to be prepared when the user switches it off: it must not go out.
        await using (var db = api.NewContext())
            await db.NotificationSchedules.Where(s => s.SlotType == "morning")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "pending").SetProperty(x => x.NextRunAt, DateTimeOffset.UtcNow));
        Assert.True((await SaveAsync(client, new { alertSlots = new[] { "evening" } })).IsSuccessStatusCode);
        Assert.Equal(["evening"], Slots(await GetAsync(client)));
        await using (var db = api.NewContext())
        {
            var morning = await db.NotificationSchedules.SingleAsync(s => s.SlotType == "morning");
            Assert.Equal((false, "idle", (DateTimeOffset?)null), (morning.IsEnabled, morning.Status, morning.NextRunAt));
        }
    }

    [Fact]
    public async Task Premium_asks_for_an_email_now_once_at_a_time_and_once_a_day()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);
        const string Url = "/api/me/alerts/now";
        static async Task<string?> Title(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();

        var free = await client.PostAsync(Url, null);
        Assert.Equal(HttpStatusCode.Forbidden, free.StatusCode);
        Assert.Equal("On-demand alerts are part of the Premium plan.", await Title(free));

        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.PlanId, (short)3)); // Premium
        static async Task<bool> Pending(HttpClient c) => (await GetAsync(c)).GetProperty("onDemandPending").GetBoolean();
        Assert.False(await Pending(client)); // nothing asked for yet
        var asked = await client.PostAsync(Url, null);
        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        Assert.StartsWith("We are looking for new jobs", (await asked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString());
        await using (var db = api.NewContext())
        {
            var row = await db.NotificationSchedules.SingleAsync(s => s.SlotType == "on_demand");
            Assert.Equal(("pending", true), (row.Status, row.NextRunAt <= DateTimeOffset.UtcNow));
        }
        Assert.True(await Pending(client)); // the Alerts tab can say it is on its way
        Assert.Equal("Your on-demand email is already on its way.", await Title(await client.PostAsync(Url, null)));

        // It is not one of the alert times, so the Alerts tab and the plan limit do not see it.
        Assert.Equal(["morning"], (await GetAsync(client)).GetProperty("alertSlots").EnumerateArray().Select(s => s.GetString()));
        Assert.True((await SaveAsync(client, new { alertSlots = new[] { "morning", "afternoon", "evening" } })).IsSuccessStatusCode);

        // Once today's on-demand email exists, the next one is tomorrow.
        await using (var db = api.NewContext())
        {
            var row = await db.NotificationSchedules.SingleAsync(s => s.SlotType == "on_demand");
            row.Status = "idle";
            db.EmailDeliveries.Add(new EmailDelivery
            {
                UserId = row.UserId, ScheduleId = row.Id, SlotType = "on_demand", PlanCode = "premium", Status = "sent",
                LocalDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime),
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal("You already had today's on-demand email. You can ask again tomorrow.", await Title(await client.PostAsync(Url, null)));
        Assert.False(await Pending(client)); // sent: no longer on its way

        // One that is still waiting is on its way; one that failed does not use up the day.
        await using (var db = api.NewContext())
            await db.EmailDeliveries.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, "ready"));
        Assert.Equal("Your on-demand email is already on its way.", await Title(await client.PostAsync(Url, null)));
        Assert.True(await Pending(client)); // prepared, waiting for the send worker
        await using (var db = api.NewContext())
            await db.EmailDeliveries.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, "failed"));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(Url, null)).StatusCode);
        await using (var db = api.NewContext())
        {
            Assert.False(await db.EmailDeliveries.AnyAsync()); // out of the way of the new one
            Assert.Equal("pending", (await db.NotificationSchedules.SingleAsync(s => s.SlotType == "on_demand")).Status);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/me/alerts", new { enabled = false })).StatusCode);
        Assert.Equal("Your alerts are paused. Switch them on first.", await Title(await client.PostAsync(Url, null)));
        Assert.False((await GetAsync(client)).GetProperty("unsubscribed").GetBoolean());

        await using (var db = api.NewContext())
            await db.Users.ExecuteUpdateAsync(u => u.SetProperty(x => x.UnsubscribedAt, DateTimeOffset.UtcNow));
        Assert.Equal("You unsubscribed from our emails. Switch your alerts on to get them again.", await Title(await client.PostAsync(Url, null)));
        Assert.True((await GetAsync(client)).GetProperty("unsubscribed").GetBoolean());
    }

    [Fact]
    public async Task Changing_roles_replaces_the_old_ones()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);

        await SaveAsync(client, new { preferences = new { primaryRole = "Frontend Engineer", secondaryRole = "Data Engineer", workModes = new[] { "remote" }, locations = Array.Empty<string>() } });

        var preferences = (await GetAsync(client)).GetProperty("preferences");
        Assert.Equal("Frontend Engineer", preferences.GetProperty("primaryRole").GetString());
        Assert.Equal("Data Engineer", preferences.GetProperty("secondaryRole").GetString());
        Assert.Equal(0, preferences.GetProperty("locations").GetArrayLength());
    }

    [Fact]
    public async Task Refuses_values_the_forms_do_not_allow()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);
        object[] invalid =
        [
            new { profile = new { fullName = "A", phone = "12", phoneCountry = "IN", phoneOnWhatsApp = true, city = "Pune" } },
            new { profile = new { fullName = "A", phone = "+919000000000", phoneCountry = "IN", phoneOnWhatsApp = true, city = "Pune", photo = "https://example.com/a.png" } },
            new { profile = new { fullName = "A" } },
            new { preferences = Preferences(workModes: ["moon"]) },
            new { preferences = Preferences(locations: []) },
            new { preferences = new { primaryRole = "Astronaut", workModes = new[] { "remote" }, locations = Array.Empty<string>() } },
            new { skills = new { skills = new[] { "C#" } } },
            new { profile = ProfileWith(phone: "+911234567890123456") }, // more than 15 digits
            new { profile = ProfileWith(linkedin: "javascript:alert(document.domain)") },
            new { profile = ProfileWith(linkedin: "data:text/html,<script>alert(1)</script>") },
            new { profile = ProfileWith(linkedin: "https://evil.example.com/linkedin.com/in/asha") },
            new { profile = ProfileWith(linkedin: "https://linkedin.com.evil.example.com/in/asha") },
            new { profile = ProfileWith(linkedin: "https://linkedin.com@evil.example.com") },
            new { skills = SkillsWith(experience: "51") },
            new { skills = SkillsWith(experience: "51 yrs") },
            new { skills = SkillsWith(experience: "-3") },
            new { skills = SkillsWith(companyTypes: ["product"]) },
            new { skills = SkillsWith(companyTypes: ["product", "product"]) },
            new { skills = SkillsWith(skills: ["React", "react", "REACT"]) }, // one skill, and three are needed
            new { alertSlots = new[] { "midnight" } },
            new { alertSlots = new[] { "evening" } }, // the one alert of the free plan is in the morning
            new { alertSlots = new[] { "morning", "evening" } }, // the free plan has one alert a day
        ];

        foreach (var details in invalid)
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, details)).StatusCode);

        Assert.Equal("Asha Iyer", (await GetAsync(client)).GetProperty("profile").GetProperty("fullName").GetString());
    }

    private static object ProfileWith(string phone = "+919000000000", string? linkedin = null) =>
        new { fullName = "Asha", phone, phoneCountry = "IN", phoneOnWhatsApp = true, city = "Pune", linkedinUrl = linkedin };

    private static object SkillsWith(string[]? skills = null, string experience = "Fresher", string[]? companyTypes = null) => new
    {
        skills = skills ?? ["C#", "SQL", "Docker"], experience, companyTypes = companyTypes ?? ["product", "gcc"],
        dreamCompanies = Array.Empty<string>(), qualification = "B.Tech / B.E.",
    };

    [Fact]
    public async Task Accepts_every_value_the_forms_can_send()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);

        foreach (var linkedin in new[] { null, "", "asha-iyer", "linkedin.com/in/asha", "https://www.linkedin.com/in/asha-iyer/?x=1", "http://in.linkedin.com/in/asha" })
            Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, new { profile = ProfileWith("+123456789012345", linkedin) })).StatusCode);
        foreach (var experience in new[] { "Fresher", "1–3 yrs", "3–5 yrs", "5–8 yrs", "1 yr", "0.5 yrs", "4.5 yrs", "50 yrs" })
            Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, new { skills = SkillsWith(experience: experience) })).StatusCode);
    }

    [Fact]
    public async Task Saves_each_entry_once_and_no_cities_for_remote_only()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);

        await SaveAsync(client, new { skills = SkillsWith(skills: ["React", "react", "SQL", "Docker "]), preferences = Preferences(workModes: ["remote"]) });

        var dashboard = await GetAsync(client);
        Assert.Equal(["React", "SQL", "Docker"], dashboard.GetProperty("skills").GetProperty("skills").EnumerateArray().Select(s => s.GetString()!));
        Assert.Equal(0, dashboard.GetProperty("preferences").GetProperty("locations").GetArrayLength());
    }

    [Fact]
    public async Task Lists_only_matching_jobs_newest_first()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        await AddJobAsync(db, "Older match", daysOld: 5);
        await AddJobAsync(db, "Remote anywhere", workMode: "remote", location: "Berlin", role: Frontend, daysOld: 2);
        await AddJobAsync(db, "Remote in another country", workMode: "remote", location: "Remote - US", countries: ["US"]);
        await AddJobAsync(db, "Remote in India", workMode: "remote", location: "Remote - India", daysOld: 3, countries: ["IN", "SG"]);
        await AddJobAsync(db, "Other city", location: "Mumbai, India");
        await AddJobAsync(db, "Other work mode", workMode: "onsite");
        await AddJobAsync(db, "Other role", role: 5);
        await AddJobAsync(db, "Other company type", companyType: 1);
        await AddJobAsync(db, "Closed", active: false);
        await AddJobAsync(db, "Too old", daysOld: 31);

        var dashboard = await GetAsync(await OnboardedClientAsync(api));

        Assert.Equal(["Remote anywhere", "Remote in India", "Older match"], Titles(dashboard));
        Assert.False(dashboard.GetProperty("hasMoreJobs").GetBoolean());
        var job = dashboard.GetProperty("jobs")[0];
        Assert.Equal("Company 2", job.GetProperty("company").GetString());
        Assert.Equal("product", job.GetProperty("companyType").GetString());
        var summary = job.GetProperty("summary").GetString()!;
        Assert.Equal(401, summary.Length);
        Assert.EndsWith("…", summary);
    }

    [Fact]
    public async Task Lists_the_other_open_jobs_with_the_users_roles_first()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        await AddJobAsync(db, "Match", daysOld: 9);
        await AddJobAsync(db, "Work mode not said", workMode: "unknown", daysOld: 10);
        await AddJobAsync(db, "Other role", role: 5, daysOld: 1);
        await AddJobAsync(db, "Other city", location: "Mumbai, India", daysOld: 4);
        await AddJobAsync(db, "Onsite", workMode: "onsite", daysOld: 3);
        await AddJobAsync(db, "Other company type", companyType: 1, daysOld: 5);
        await AddJobAsync(db, "Closed", role: 5, active: false);
        await AddJobAsync(db, "Too old", role: 5, daysOld: 31);
        var client = await OnboardedClientAsync(api);

        var dashboard = await GetAsync(client);

        Assert.Equal(["Match", "Work mode not said"], Titles(dashboard));
        Assert.Equal(["Onsite", "Other city", "Other company type", "Other role"], Titles(dashboard, "otherJobs"));
        Assert.All(dashboard.GetProperty("otherJobs").EnumerateArray(), j => Assert.False(j.GetProperty("matches").GetBoolean()));
        Assert.False(dashboard.GetProperty("hasMoreOtherJobs").GetBoolean());

        await db.Companies.Where(c => c.CompanyTypeId == 1).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));
        Assert.DoesNotContain("Other company type", Titles(await GetAsync(client), "otherJobs"));
    }

    [Fact]
    public async Task Every_job_can_be_loaded_page_by_page()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        for (var i = 0; i < 103; i++)
        {
            await AddJobAsync(db, $"Match {i}", daysOld: 1 + i / 100.0);
            await AddJobAsync(db, $"Other {i}", role: 5, daysOld: 1 + i / 100.0);
        }
        var client = await OnboardedClientAsync(api);
        Task<JsonElement> Page(bool matches, int skip) =>
            client.GetFromJsonAsync<JsonElement>($"/api/jobs?matches={(matches ? "true" : "false")}&skip={skip}");

        var dashboard = await GetAsync(client);
        Assert.True(dashboard.GetProperty("hasMoreOtherJobs").GetBoolean());
        foreach (var (matches, list, name) in new[] { (true, "jobs", "Match"), (false, "otherJobs", "Other") })
        {
            var rest = await Page(matches, 100);
            Assert.False(rest.GetProperty("hasMore").GetBoolean());
            Assert.Equal(Enumerable.Range(0, 103).Select(i => $"{name} {i}"), Titles(dashboard, list).Concat(Titles(rest)));
            Assert.All(rest.GetProperty("jobs").EnumerateArray(), j => Assert.Equal(matches, j.GetProperty("matches").GetBoolean()));
        }

        Assert.Empty(Titles(await Page(false, 500)));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/jobs?matches=false&skip=-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/jobs")).StatusCode);
        Assert.Empty(Titles(await (await api.SignedInClientAsync("owner")).GetFromJsonAsync<JsonElement>("/api/jobs")));
    }

    [Fact]
    public async Task Hides_the_jobs_of_a_company_that_is_switched_off()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        await AddJobAsync(db, "Matching");
        await db.Companies.ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));

        var dashboard = await GetAsync(await OnboardedClientAsync(api));
        Assert.Empty(Titles(dashboard));
        Assert.Empty(Titles(dashboard, "otherJobs"));
    }

    [Fact]
    public async Task Deleting_the_account_leaves_no_name_or_email_behind()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);
        await using var db = api.NewContext();
        var id = await db.Users.Select(u => u.Id).SingleAsync();
        const string Snapshot = """{"email":"asha@example.com","fullName":"Asha Iyer"}""";
        db.AuditLogs.AddRange(
            new AuditLog { Action = "user.plan", EntityType = "user", EntityId = id.ToString(), BeforeJson = Snapshot, AfterJson = Snapshot },
            new AuditLog { Action = "company.create", EntityType = "company", EntityId = "1", AfterJson = """{"name":"Acme"}""" });
        Payment Unmatched(string n, string email) => new()
        {
            Id = Guid.NewGuid(), ProviderPaymentId = n, Email = email, AmountPaise = 100, Status = "review",
            RawPayload = $$"""{"email":"{{email}}"}""", CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Payments.AddRange(Unmatched("pay_1", "asha@example.com"), Unmatched("pay_2", "ravi@example.com"));
        await db.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/me")).StatusCode);

        await using var read = api.NewContext();
        Assert.Empty(read.Users);
        var log = await read.AuditLogs.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(("user.plan", null, null), (log[0].Action, log[0].BeforeJson, log[0].AfterJson));
        Assert.Contains("Acme", log[1].AfterJson);
        var payments = await read.Payments.OrderBy(p => p.ProviderPaymentId).ToListAsync();
        Assert.Equal((null, null), (payments[0].Email, payments[0].RawPayload));
        Assert.Equal("ravi@example.com", payments[1].Email);
    }

    [Fact]
    public async Task The_same_job_can_be_marked_from_several_places_at_once()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        var client = await OnboardedClientAsync(api);
        for (var i = 0; i < 10; i++)
        {
            var job = await AddJobAsync(db, $"Job {i}");
            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
                client.PutAsJsonAsync($"/api/me/jobs/{job}", new { saved = true, applied = true })));
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        }
        Assert.Equal(10, await db.UserJobs.CountAsync(m => m.IsSaved && m.AppliedAt != null));
    }

    [Fact]
    public async Task Keeps_saved_and_applied_jobs_even_when_they_no_longer_match()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        var matching = await AddJobAsync(db, "Matching");
        var other = await AddJobAsync(db, "Closed", active: false);
        var client = await OnboardedClientAsync(api);

        async Task<HttpStatusCode> MarkAsync(long id, bool saved, bool applied) =>
            (await client.PutAsJsonAsync($"/api/me/jobs/{id}", new { saved, applied })).StatusCode;
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(matching, true, false));
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(matching, true, true));
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(other, false, true));
        Assert.Equal(HttpStatusCode.NotFound, await MarkAsync(999_999, true, false));

        var marks = (await GetAsync(client)).GetProperty("jobs").EnumerateArray().Select(j => (
            j.GetProperty("title").GetString(), j.GetProperty("matches").GetBoolean(),
            j.GetProperty("saved").GetBoolean(), j.GetProperty("applied").GetBoolean()));
        Assert.Equal([("Matching", true, true, true), ("Closed", false, false, true)], marks);

        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(other, false, false));
        Assert.Equal(["Matching"], Titles(await GetAsync(client)));
    }

    [Fact]
    public async Task Pauses_alerts_and_shows_the_recent_ones()
    {
        await using var api = await NewApiAsync();
        var client = await OnboardedClientAsync(api);
        await using var db = api.NewContext();
        var userId = await db.Users.Select(u => u.Id).SingleAsync();
        db.EmailDeliveries.AddRange(
            new EmailDelivery { UserId = userId, SlotType = "morning", LocalDate = new(2026, 12, 10), PlanCode = "free", JobCount = 4, Status = "sent", SentAt = DateTimeOffset.UtcNow },
            new EmailDelivery { UserId = userId, SlotType = "morning", LocalDate = new(2026, 12, 11), PlanCode = "free", JobCount = 2 });
        await db.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/me/alerts", new { enabled = false })).StatusCode);

        var dashboard = await GetAsync(client);
        Assert.False(dashboard.GetProperty("alertsEnabled").GetBoolean());
        Assert.Equal(4, Assert.Single(dashboard.GetProperty("recentAlerts").EnumerateArray()).GetProperty("jobCount").GetInt32());
    }

    [Fact]
    public async Task Users_see_only_their_own_data()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        var job = await AddJobAsync(db, "Matching");
        var asha = await OnboardedClientAsync(api);
        await asha.PutAsJsonAsync($"/api/me/jobs/{job}", new { saved = true, applied = false });

        var owner = await GetAsync(await api.SignedInClientAsync("owner"));

        Assert.Equal(JsonValueKind.Null, owner.GetProperty("profile").ValueKind);
        Assert.Empty(Titles(owner));
    }

    [Fact]
    public async Task Deleting_the_account_removes_everything_of_this_user_only()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        var job = await AddJobAsync(db, "Matching");
        var asha = await OnboardedClientAsync(api);
        await asha.PutAsJsonAsync($"/api/me/jobs/{job}", new { saved = true, applied = false });
        await OnboardedClientAsync(api, "owner");

        Assert.Equal(HttpStatusCode.NoContent, (await asha.DeleteAsync("/api/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await asha.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal("owner@example.com", (await db.Users.SingleAsync()).Email);
        Assert.Equal((1, 2, 1, 0), (await db.UserPreferences.CountAsync(), await db.UserRoles.CountAsync(),
            await db.NotificationSchedules.CountAsync(), await db.UserJobs.CountAsync()));
    }

    [Fact]
    public async Task The_only_admin_cannot_delete_their_account()
    {
        await using var api = await NewApiAsync();
        var owner = await api.SignedInClientAsync("owner");
        await api.SignedInClientAsync("asha");

        var refused = await owner.DeleteAsync("/api/me");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("You are the only admin", await refused.Content.ReadAsStringAsync());

        // A disabled admin cannot help either; an active one can.
        await using var db = api.NewContext();
        var asha = db.Users.Where(u => u.Email == "asha@example.com");
        await asha.ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, "admin").SetProperty(u => u.IsActive, false));
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync("/api/me")).StatusCode);
        await asha.ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, true));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task A_state_finds_its_cities_and_an_excluded_word_only_whole_words()
    {
        await using var api = await NewApiAsync();
        await using var db = api.NewContext();
        await AddJobAsync(db, "International Backend Engineer", location: "Bengaluru, India", daysOld: 1);
        await AddJobAsync(db, "Backend Engineer", location: "Bangalore", daysOld: 2);
        await AddJobAsync(db, "Other state", location: "Pune, India");
        await AddJobAsync(db, "Backend INTERN", location: "Bengaluru, India");
        await AddJobAsync(db, "Intern (C++)", location: "Bengaluru, India");
        var client = await OnboardedClientAsync(api);
        await SaveAsync(client, new { preferences = Preferences(workModes: ["hybrid"], locations: ["Karnataka"]) });
        await db.UserPreferences.ExecuteUpdateAsync(p => p.SetProperty(x => x.ExcludedKeywords, new[] { "intern", "C++", " " }));

        Assert.Equal(["International Backend Engineer", "Backend Engineer"], Titles(await GetAsync(client)));
    }

    [Fact]
    public async Task Loads_with_a_fixed_number_of_queries()
    {
        var connectionString = await pg.CreateDatabaseAsync();
        await using var api = new ApiFactory(connectionString);
        var counter = new QueryCounter();
        await using var counted = api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped(_ =>
            new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(connectionString).UseSnakeCaseNamingConvention().AddInterceptors(counter).Options))));
        await using var db = api.NewContext();
        for (var i = 0; i < 105; i++) await AddJobAsync(db, $"Job {i}");
        var client = counted.CreateClient();
        await client.PostAsJsonAsync("/api/auth/google", new { credential = "asha" });
        await SaveAsync(client, new { profile = Profile, preferences = Preferences(), skills = Skills, alertSlots = new[] { "morning" } });

        counter.Count = 0;
        var dashboard = await GetAsync(client);

        Assert.Equal(100, dashboard.GetProperty("jobs").GetArrayLength());
        Assert.True(dashboard.GetProperty("hasMoreJobs").GetBoolean());
        Assert.Equal(7, counter.Count); // one checks the session, six load the dashboard
    }

    private sealed class QueryCounter : DbCommandInterceptor
    {
        public int Count;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Count);
            return ValueTask.FromResult(result);
        }
    }
}
