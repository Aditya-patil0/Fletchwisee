using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Housekeeping;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>The daily cleanup of rows that are no longer needed.</summary>
[Collection(PostgresCollection.Name)]
public class DataCleanupTests(PostgresFixture pg)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static DataCleanup Cleanup(AppDbContext db, CleanupOptions? options = null) =>
        new(db, Options.Create(options ?? new CleanupOptions { BatchSize = 2 }), TimeProvider.System, NullLogger<DataCleanup>.Instance);

    /// <summary>For every table, rows just past the keep period and rows still inside it.</summary>
    private async Task<(AppDbContext Db, Guid User)> SetUpAsync()
    {
        var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        var user = db.Users.Add(new User { Id = Guid.NewGuid(), GoogleSub = "r", Email = "ravi@example.com", FullName = "Ravi" }).Entity;
        var company = db.Companies.Add(new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2 }).Entity;
        await db.SaveChangesAsync();

        Job NewJob(string id, bool active, int closedDaysAgo) => new()
        {
            CompanyId = company.Id, ExternalId = id, Title = id, Url = "https://example.com/" + id, IsActive = active,
            FirstSeenAt = Now.AddDays(-closedDaysAgo - 10), LastSeenAt = Now.AddDays(-closedDaysAgo),
        };
        var oldClosed = NewJob("old-closed", false, 31);
        var oldClosedSaved = NewJob("old-closed-saved", false, 60);
        var oldClosedApplied = NewJob("old-closed-applied", false, 60);
        var recentClosed = NewJob("recent-closed", false, 5);
        var oldButOpen = NewJob("old-open", true, 60);
        var oldClosed2 = NewJob("old-closed-2", false, 45);
        var oldClosed3 = NewJob("old-closed-3", false, 90);
        db.Jobs.AddRange(oldClosed, oldClosedSaved, oldClosedApplied, recentClosed, oldButOpen, oldClosed2, oldClosed3);
        await db.SaveChangesAsync();
        db.UserJobs.AddRange(
            new UserJob { UserId = user.Id, JobId = oldClosedSaved.Id, IsSaved = true },
            new UserJob { UserId = user.Id, JobId = oldClosedApplied.Id, AppliedAt = Now.AddDays(-70) });

        EmailDelivery Email(int daysAgo, string status) => new()
        {
            UserId = user.Id, SlotType = "morning", LocalDate = DateOnly.FromDateTime(Now.AddDays(-daysAgo).UtcDateTime),
            PlanCode = "free", JobCount = 1, TotalMatches = 1, Status = status, QueuedAt = Now.AddDays(-daysAgo),
        };
        var oldSent = Email(181, "sent");
        db.EmailDeliveries.AddRange(oldSent, Email(200, "failed"), Email(190, "bounced"), Email(185, "ready"), Email(10, "sent"));
        await db.SaveChangesAsync();
        db.UserJobDeliveries.Add(new UserJobDelivery { UserId = user.Id, JobId = oldButOpen.Id, DeliveryId = oldSent.Id, Position = 1 });

        db.FetchRuns.AddRange(
            new FetchRun { SlotType = "morning", Status = "success", StartedAt = Now.AddDays(-91) },
            new FetchRun { SlotType = "evening", Status = "running", StartedAt = Now.AddDays(-100) },
            new FetchRun { SlotType = "morning", Status = "failed", StartedAt = Now.AddDays(-2) });
        db.AuditLogs.AddRange(
            new AuditLog { Action = "update", EntityType = "company", EntityId = "1", CreatedAt = Now.AddDays(-366) },
            new AuditLog { Action = "update", EntityType = "company", EntityId = "1", CreatedAt = Now.AddDays(-30) });
        db.WebhookEvents.AddRange(
            new WebhookEvent { Id = "evt_old", ReceivedAt = Now.AddDays(-31) },
            new WebhookEvent { Id = "evt_new", ReceivedAt = Now.AddDays(-1) });
        await db.SaveChangesAsync();
        return (db, user.Id);
    }

    [Fact]
    public async Task Deletes_companies_from_job_apis_that_have_no_job_left()
    {
        await using var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        Company Add(string name, string ats = Company.FromApi, bool active = true, short type = CompanyType.OtherId, int days = 31) =>
            db.Companies.Add(new Company
            {
                Name = name, AtsType = ats, AtsSlug = name, CompanyTypeId = type, IsActive = active, CreatedAt = Now.AddDays(-days), UpdatedAt = Now.AddDays(-days),
            }).Entity;
        Add("empty-1");
        Add("empty-2");
        Add("empty-3");
        Add("new", days: 2);
        Add("switched-off", active: false);
        Add("typed", type: 2);
        Add("board", ats: "greenhouse");
        var hiring = Add("hiring");
        await db.SaveChangesAsync();
        db.Jobs.Add(new Job { CompanyId = hiring.Id, ExternalId = "1", Title = "Job", Url = "https://example.com/1", FirstSeenAt = Now, LastSeenAt = Now });
        await db.SaveChangesAsync();

        Assert.Equal(3, (await Cleanup(db).RunAsync(default)).Companies);
        Assert.Equal(["board", "hiring", "new", "switched-off", "typed"], await db.Companies.OrderBy(c => c.Name).Select(c => c.Name).ToListAsync());
    }

    [Fact]
    public async Task Deletes_only_rows_past_their_keep_period_in_batches()
    {
        var (db, _) = await SetUpAsync();

        // A batch size of 2 makes the three old closed jobs and three old finished emails take two batches each.
        var result = await Cleanup(db).RunAsync(default);

        Assert.Equal(new CleanupResult(ClosedJobs: 3, Emails: 3, FetchRuns: 1, AuditEntries: 1, WebhookEvents: 1), result);
        Assert.Equal(
            ["old-closed-applied", "old-closed-saved", "old-open", "recent-closed"],
            await db.Jobs.OrderBy(j => j.ExternalId).Select(j => j.ExternalId).ToListAsync());
        Assert.Equal(["ready", "sent"], await db.EmailDeliveries.OrderBy(e => e.Status).Select(e => e.Status).ToListAsync());
        Assert.False(await db.UserJobDeliveries.AnyAsync()); // went with its email
        Assert.Equal(["failed", "running"], await db.FetchRuns.OrderBy(r => r.Status).Select(r => r.Status).ToListAsync());
        Assert.Equal(1, await db.AuditLogs.CountAsync());
        Assert.Equal(["evt_new"], await db.WebhookEvents.Select(w => w.Id).ToListAsync());
        Assert.Equal(2, await db.UserJobs.CountAsync());

        // A second run finds nothing left to delete.
        Assert.Equal(0, (await Cleanup(db).RunAsync(default)).Total);
    }

    [Fact]
    public async Task Clears_names_and_emails_of_deleted_accounts_from_the_activity_log()
    {
        var (db, user) = await SetUpAsync();
        await using var _db = db;
        AuditLog Entry(string type, string id) => new()
        {
            Action = "x", EntityType = type, EntityId = id, CreatedAt = Now, BeforeJson = "{}", AfterJson = """{"email":"a@example.com"}""",
        };
        db.AuditLogs.AddRange(Entry("user", user.ToString()), Entry("user", Guid.NewGuid().ToString()), Entry("company", "7"));
        await db.SaveChangesAsync();

        await Cleanup(db).RunAsync(default);

        var kept = await db.AuditLogs.AsNoTracking().Where(a => a.Action == "x").OrderBy(a => a.Id).ToListAsync();
        Assert.Equal([true, false, true], kept.Select(a => a.AfterJson != null));
        Assert.Equal([true, false, true], kept.Select(a => a.BeforeJson != null));
    }

    [Fact]
    public async Task Deletes_old_confirmation_codes_but_not_live_ones_or_ones_that_still_unlock()
    {
        var (db, user) = await SetUpAsync();
        await using var _db = db;
        OtpChallenge Code(string id, int expiredHoursAgo, int? verifiedMinutesAgo = null) => new()
        {
            Id = Guid.NewGuid(), UserId = user, Purpose = OtpPurposes.UserDisable, CodeHash = [1], AttemptsLeft = 5,
            ExpiresAt = Now.AddHours(-expiredHoursAgo), CreatedAt = Now.AddHours(-expiredHoursAgo - 1),
            VerifiedAt = verifiedMinutesAgo is { } m ? Now.AddMinutes(-m) : null,
        };
        var old = Code("old", 30);
        var oldVerified = Code("old-verified", 30, verifiedMinutesAgo: 600);
        var recent = Code("recent", 2);
        var live = Code("live", -1);
        var stillUnlocks = Code("unlocks", 30, verifiedMinutesAgo: 5);
        db.OtpChallenges.AddRange(old, oldVerified, recent, live, stillUnlocks);
        await db.SaveChangesAsync();

        var result = await Cleanup(db).RunAsync(default);

        Assert.Equal(2, result.Otps);
        var left = await db.OtpChallenges.AsNoTracking().Select(c => c.Id).ToListAsync();
        Assert.Equal(new[] { recent.Id, live.Id, stillUnlocks.Id }.Order(), left.Order());
    }

    [Fact]
    public async Task A_keep_period_of_zero_keeps_that_table_forever()
    {
        var (db, _) = await SetUpAsync();

        var result = await Cleanup(db, new CleanupOptions
        {
            ClosedJobDays = 0, EmailDays = 0, FetchRunDays = 0, AuditDays = -1, WebhookEventDays = 0,
        }).RunAsync(default);

        Assert.Equal(0, result.Total);
        Assert.Equal(7, await db.Jobs.CountAsync());
        Assert.Equal(5, await db.EmailDeliveries.CountAsync());
    }
}
