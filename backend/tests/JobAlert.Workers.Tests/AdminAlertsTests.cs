using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Alerts;
using JobAlert.Workers.Fetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>The emails to admins that the fetch worker sends when a run fails or a company starts failing.</summary>
[Collection(PostgresCollection.Name)]
public class AdminAlertsTests(PostgresFixture pg)
{
    private sealed class Boards(params string[] failing) : IJobSource
    {
        public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken ct) =>
            Task.FromResult(failing.Contains(company.AtsSlug)
                ? JobSourceResult.Fail(JobSourceFailure.ServerError, "Greenhouse answered 500")
                : JobSourceResult.Success([]));
    }

    private sealed class FakeSender : IEmailSender
    {
        public List<OutgoingEmail> Sent { get; } = [];

        public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct)
        {
            Sent.Add(email);
            return Task.FromResult(SendResult.Accepted());
        }
    }

    private static AdminAlerts Alerts(AppDbContext db, FakeSender sender, string from = "alerts@example.com") =>
        new(db, sender,
            Options.Create(new EmailOptions { FromAddress = from, MessageIdDomain = "example.com" }),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["App:PublicUrl"] = "https://fletchwisee.example" }).Build(),
            NullLogger<AdminAlerts>.Instance);

    private static Task<FetchRunResult> FetchAsync(AppDbContext db, IJobSource source, AdminAlerts alerts) =>
        new FetchProcessor(db, source, Options.Create(new FetchOptions { DelayMs = 0 }), NullLogger<FetchProcessor>.Instance, alerts)
            .RunSlotAsync("morning", default);

    private static async Task<AppDbContext> SetUpAsync(PostgresFixture pg, short failuresSoFar = 0)
    {
        var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        db.Companies.AddRange(
            new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2, ConsecutiveFailures = failuresSoFar, LastFetchedAt = DateTimeOffset.UtcNow.AddDays(-1) },
            new Company { Name = "Globex", AtsSlug = "globex", CompanyTypeId = 2, LastFetchedAt = DateTimeOffset.UtcNow.AddDays(-1) });
        db.Users.AddRange(
            new User { GoogleSub = "a", Email = "admin@example.com", FullName = "Asha", Role = "admin" },
            new User { GoogleSub = "b", Email = "user@example.com", Role = "user" },
            new User { GoogleSub = "c", Email = "old-admin@example.com", Role = "admin", IsActive = false });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task A_company_that_reaches_the_failure_limit_is_reported_once_to_the_active_admins()
    {
        await using var db = await SetUpAsync(pg, failuresSoFar: 4); // the limit is 5
        var sender = new FakeSender();

        await FetchAsync(db, new Boards("acme"), Alerts(db, sender));

        var mail = Assert.Single(sender.Sent);
        Assert.Equal(("admin@example.com", "[Fletchwisee] A company keeps failing"), (mail.ToAddress, mail.Subject));
        Assert.Contains("Acme failed 5 times in a row: Greenhouse answered 500", mail.TextBody);
        Assert.Contains("https://fletchwisee.example/admin", mail.TextBody);

        Assert.Contains("href=\"https://fletchwisee.example/admin\"", mail.HtmlBody);
        Assert.Contains("What to do", mail.HtmlBody);

        // Failing a sixth time is not news.
        await FetchAsync(db, new Boards("acme"), Alerts(db, sender));
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task A_run_where_every_company_failed_is_reported()
    {
        await using var db = await SetUpAsync(pg);
        var sender = new FakeSender();

        var run = await FetchAsync(db, new Boards("acme", "globex"), Alerts(db, sender));

        Assert.Equal("failed", run.Status);
        var mail = Assert.Single(sender.Sent);
        Assert.Equal("[Fletchwisee] All companies failed in the morning fetch run", mail.Subject);
        Assert.Contains("Globex: Greenhouse answered 500", mail.TextBody);
    }

    [Fact]
    public async Task One_failing_company_below_the_limit_or_without_email_settings_sends_nothing()
    {
        await using var db = await SetUpAsync(pg, failuresSoFar: 4);
        var sender = new FakeSender();

        await FetchAsync(db, new Boards("globex"), Alerts(db, sender)); // its first failure
        Assert.Empty(sender.Sent);

        var run = await FetchAsync(db, new Boards("acme"), Alerts(db, sender, from: "")); // reaches the limit
        Assert.Equal("partial", run.Status); // the run itself goes on
        Assert.Empty(sender.Sent);
    }
}
