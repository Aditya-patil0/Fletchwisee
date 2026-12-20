using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Fetch;
using JobAlert.Workers.Prepare;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>
/// The whole pipeline on a real database: fetch (W1) with a fake Greenhouse, prepare (W2), and send (W3) with a fake
/// email sender, for four users. Each worker runs its normal code; only the outside services are replaced.
/// </summary>
[Collection(PostgresCollection.Name)]
public class EndToEndTests(PostgresFixture pg)
{
    // Seeded by the migrations.
    private const int Backend = 1;
    private const int Frontend = 2;
    private const short Service = 1;
    private const short Product = 2;
    private const short Free = 1;
    private const short Pro = 2;

    private sealed class FakeGreenhouse(Dictionary<string, FetchedJob[]> boards) : IJobSource
    {
        public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken ct) =>
            Task.FromResult(JobSourceResult.Success(boards.GetValueOrDefault(company.AtsSlug, [])));
    }

    private sealed class FakeSender : IEmailSender
    {
        public List<OutgoingEmail> Sent { get; } = [];

        public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct)
        {
            lock (Sent) Sent.Add(email);
            return Task.FromResult(SendResult.Accepted());
        }
    }

    private static FetchedJob Job(string id, string title) =>
        new(id, title, "Pune, India", null, $"https://example.com/jobs/{id}", "About the role", DateTimeOffset.UtcNow.AddHours(-2), "onsite");

    private static readonly FakeGreenhouse Greenhouse = new(new()
    {
        // Six backend jobs and one frontend job at a product company.
        ["acme"] = [.. Enumerable.Range(1, 6).Select(i => Job($"a{i}", $"Backend Engineer {i}")), Job("a7", "Frontend Developer")],
        // A backend job at a service company, which none of the users follows.
        ["globex"] = [Job("g1", "Senior Backend Engineer")],
    });

    private static UnsubscribeLinks Links() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://fletchwisee.example",
            ["Jwt:Key"] = "a-test-signing-key-of-more-than-32-characters",
        }).Build());

    private static Task<FetchRunResult> FetchAsync(AppDbContext db) =>
        new FetchProcessor(db, Greenhouse, Options.Create(new FetchOptions { DelayMs = 0 }), NullLogger<FetchProcessor>.Instance)
            .RunSlotAsync("morning", default);

    private static Task<PrepareBatchResult> PrepareAsync(AppDbContext db) =>
        new PrepareProcessor(db, Options.Create(new PrepareOptions()), NullLogger<PrepareProcessor>.Instance).ProcessBatchAsync(default);

    private static Task<SendBatchResult> SendAsync(AppDbContext db, FakeSender sender) =>
        new SendProcessor(db, new EmailTemplateRenderer(TimeProvider.System), sender,
                Options.Create(new SendOptions { RatePerSec = 1000 }),
                Options.Create(new EmailOptions { FromAddress = "alerts@example.com", MessageIdDomain = "example.com" }),
                Links(), NullLogger<SendProcessor>.Instance)
            .ProcessBatchAsync(default);

    /// <summary>A user who finished onboarding, follows one role at product companies, and wants the morning alert.</summary>
    private static async Task<User> AddUserAsync(AppDbContext db, string name, short plan, int role, Action<User>? change = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(), GoogleSub = "sub-" + name, Email = $"{name.ToLowerInvariant()}@example.com", FullName = name, PlanId = plan,
            OnboardingCompleted = true,
        };
        change?.Invoke(user);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role, IsPrimary = true });
        db.UserCompanyTypes.Add(new UserCompanyType { UserId = user.Id, CompanyTypeId = Product });
        db.UserPreferences.Add(new UserPreferences { UserId = user.Id, WorkModes = ["onsite", "hybrid"], PreferredLocations = ["Pune, Maharashtra"] });
        // Midnight local time has passed, so the slot is due as soon as the fetch plans it.
        db.NotificationSchedules.Add(new NotificationSchedule { UserId = user.Id, SlotType = "morning", LocalTime = new TimeOnly(0, 0) });
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Jobs_go_from_greenhouse_to_the_right_inboxes_once()
    {
        await using var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        db.Companies.AddRange(
            new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = Product },
            new Company { Name = "Globex", AtsSlug = "globex", CompanyTypeId = Service });
        await db.SaveChangesAsync();
        var asha = await AddUserAsync(db, "Asha", Pro, Backend);
        var ravi = await AddUserAsync(db, "Ravi", Free, Backend);
        var meera = await AddUserAsync(db, "Meera", Pro, Backend, u => u.UnsubscribedAt = DateTimeOffset.UtcNow);
        var vikram = await AddUserAsync(db, "Vikram", Pro, Frontend);
        await db.UserPreferences.Where(p => p.UserId == vikram.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.WorkModes, new[] { "remote" })); // the frontend job is onsite
        var sender = new FakeSender();

        // W1: stores the jobs, matches them to roles, and plans the morning slot of the users who get emails.
        var fetch = await FetchAsync(db);
        Assert.Equal(("success", 2, 8, 8, 3), (fetch.Status, fetch.Companies, fetch.JobsSeen, fetch.JobsNew, fetch.UsersPlanned));
        Assert.Equal(7, await db.JobRoleMatches.CountAsync(m => m.RoleId == Backend));

        // W2: Asha and Ravi get their jobs. Vikram has no matching job, so his email only says so. Meera was never planned.
        var prepare = await PrepareAsync(db);
        Assert.Equal(new PrepareBatchResult(3, 3, 0, 0, 0, 0, Empty: 1), prepare);

        // W3: all three emails go out.
        Assert.Equal(new SendBatchResult(3, 3, 0, 0), await SendAsync(db, sender));

        var emails = await db.EmailDeliveries.AsNoTracking().ToDictionaryAsync(e => e.UserId);
        Assert.Equal(new[] { asha.Id, ravi.Id, vikram.Id }.Order(), emails.Keys.Order());
        Assert.Equal(("sent", 0, 0), (emails[vikram.Id].Status, (int)emails[vikram.Id].JobCount, (int)emails[vikram.Id].TotalMatches));
        Assert.Contains("no new jobs this time", sender.Sent.Single(m => m.ToAddress == "vikram@example.com").HtmlBody);
        Assert.Equal(("sent", "pro", 6, 6), (emails[asha.Id].Status, emails[asha.Id].PlanCode, (int)emails[asha.Id].JobCount, (int)emails[asha.Id].TotalMatches));
        Assert.Equal(("sent", "free", 3, 6), (emails[ravi.Id].Status, emails[ravi.Id].PlanCode, (int)emails[ravi.Id].JobCount, (int)emails[ravi.Id].TotalMatches));
        Assert.Equal(9, await db.UserJobDeliveries.CountAsync());

        var toAsha = sender.Sent.Single(m => m.ToAddress == "asha@example.com");
        var toRavi = sender.Sent.Single(m => m.ToAddress == "ravi@example.com");
        Assert.Contains("Backend Engineer 1", toAsha.HtmlBody);
        Assert.DoesNotContain("Frontend Developer", toAsha.HtmlBody);
        Assert.DoesNotContain("Senior Backend Engineer", toAsha.HtmlBody); // a service company
        Assert.Contains("+3 more", toRavi.HtmlBody);
        Assert.All(sender.Sent, m => Assert.StartsWith("https://fletchwisee.example/api/unsubscribe?token=", m.OneClickUnsubscribeUrl));
        Assert.Equal(emails[asha.Id].ProviderMessageId, toAsha.MessageId);

        var slots = await db.NotificationSchedules.AsNoTracking().ToDictionaryAsync(s => s.UserId);
        Assert.All(slots.Values, s => Assert.Equal("idle", s.Status));
        Assert.Null(slots[meera.Id].NextRunAt);

        // The next run of the same slot finds nothing new, so nobody gets the same jobs twice.
        await FetchAsync(db);
        var again = await PrepareAsync(db);
        Assert.Equal(0, again.Prepared);
        Assert.Equal(SendBatchResult.None, await SendAsync(db, sender));
        Assert.Equal(3, sender.Sent.Count);
    }
}
