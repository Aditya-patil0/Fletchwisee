using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Recovery;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>Recovery statements D (stuck "sending" emails) and E (stale "ready" emails).</summary>
[Collection(PostgresCollection.Name)]
public class RecoveryEmailTests
{
    private readonly PostgresFixture _pg;

    public RecoveryEmailTests(PostgresFixture pg) => _pg = pg;

    private static StartupRecoveryService Service(string cs)
    {
        var services = new ServiceCollection();
        services.AddLogging().AddOptions<RecoveryOptions>();
        services.AddScoped(_ => PostgresFixture.NewContext(cs)).AddScoped<StuckWorkRepair>();
        return new StartupRecoveryService(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RecoveryOptions()),
            NullLogger<StartupRecoveryService>.Instance);
    }

    /// <summary>Seeds a user (one delivery each, so the unique key never clashes) and a delivery with two job links.</summary>
    private static async Task<long> SeedAsync(
        AppDbContext db, string status, short attempts = 1, TimeSpan? lockedAgo = null, TimeSpan? queuedAgo = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(), GoogleSub = Guid.NewGuid().ToString("N"),
            Email = $"{Guid.NewGuid():N}@example.com",
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        db.Users.Add(user);

        var company = await db.Companies.FirstOrDefaultAsync();
        if (company is null)
        {
            company = new Company
            {
                Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2,
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
            };
            db.Companies.Add(company);
            await db.SaveChangesAsync();
        }

        var jobs = Enumerable.Range(1, 2).Select(i => new Job
        {
            CompanyId = company.Id, ExternalId = Guid.NewGuid().ToString("N"), Title = $"Engineer {i}",
            Url = "https://example.com/job", WorkMode = "remote",
            FirstSeenAt = DateTimeOffset.UtcNow, LastSeenAt = DateTimeOffset.UtcNow,
        }).ToList();
        db.Jobs.AddRange(jobs);
        await db.SaveChangesAsync();

        var delivery = new EmailDelivery
        {
            UserId = user.Id, SlotType = "morning", LocalDate = DateOnly.FromDateTime(DateTime.UtcNow),
            PlanCode = "pro", JobCount = 2, TotalMatches = 2, Status = status, Attempts = attempts,
            QueuedAt = DateTimeOffset.UtcNow - (queuedAgo ?? TimeSpan.FromMinutes(1)),
            NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1),
            LockedAt = lockedAgo is null ? null : DateTimeOffset.UtcNow - lockedAgo,
        };
        db.EmailDeliveries.Add(delivery);
        await db.SaveChangesAsync();

        db.UserJobDeliveries.AddRange(jobs.Select((j, i) => new UserJobDelivery
        {
            UserId = user.Id, JobId = j.Id, DeliveryId = delivery.Id, Position = (short)(i + 1),
        }));
        await db.SaveChangesAsync();
        return delivery.Id;
    }

    private static Task<EmailDelivery> LoadAsync(string cs, long id) =>
        PostgresFixture.NewContext(cs).EmailDeliveries.AsNoTracking().SingleAsync(d => d.Id == id);

    private static Task<int> LinksAsync(string cs, long id) =>
        PostgresFixture.NewContext(cs).UserJobDeliveries.CountAsync(x => x.DeliveryId == id);

    [Fact]
    public async Task Stuck_sending_email_with_attempts_left_goes_back_to_ready_and_keeps_its_jobs()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long id;
        await using (var db = PostgresFixture.NewContext(cs))
            id = await SeedAsync(db, "sending", attempts: 1, lockedAgo: TimeSpan.FromMinutes(30));

        await Service(cs).StartAsync(default);

        var d = await LoadAsync(cs, id);
        Assert.Equal("ready", d.Status);
        Assert.Null(d.LockedAt);
        Assert.Equal(1, d.Attempts);
        Assert.True(d.NextAttemptAt <= DateTimeOffset.UtcNow);
        Assert.Equal(2, await LinksAsync(cs, id));
    }

    [Fact]
    public async Task Stuck_sending_email_with_attempts_used_fails_and_releases_its_jobs()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long id;
        await using (var db = PostgresFixture.NewContext(cs))
            id = await SeedAsync(db, "sending", attempts: 5, lockedAgo: TimeSpan.FromMinutes(30));

        await Service(cs).StartAsync(default);

        var d = await LoadAsync(cs, id);
        Assert.Equal("failed", d.Status);
        Assert.Null(d.LockedAt);
        Assert.Equal(0, await LinksAsync(cs, id));
    }

    [Fact]
    public async Task Sending_email_that_is_not_stuck_yet_is_left_alone()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long id;
        await using (var db = PostgresFixture.NewContext(cs))
            id = await SeedAsync(db, "sending", attempts: 5, lockedAgo: TimeSpan.FromMinutes(5));

        await Service(cs).StartAsync(default);

        Assert.Equal("sending", (await LoadAsync(cs, id)).Status);
        Assert.Equal(2, await LinksAsync(cs, id));
    }

    [Fact]
    public async Task The_send_worker_repairs_stuck_emails_while_the_app_runs()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long stuck, exhausted, busy;
        await using (var db = PostgresFixture.NewContext(cs))
        {
            stuck = await SeedAsync(db, "sending", attempts: 1, lockedAgo: TimeSpan.FromMinutes(16));
            exhausted = await SeedAsync(db, "sending", attempts: 5, lockedAgo: TimeSpan.FromMinutes(16));
            busy = await SeedAsync(db, "sending", attempts: 1, lockedAgo: TimeSpan.FromMinutes(14)); // maybe another instance
        }
        // No sender address, so the worker repairs but sends nothing.
        var services = new ServiceCollection().AddLogging();
        services.AddOptions<RecoveryOptions>();
        services.AddOptions<SendOptions>();
        services.AddOptions<EmailOptions>();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddSingleton<UnsubscribeLinks>().AddSingleton(TimeProvider.System);
        services.AddSingleton<IEmailSender, SmtpEmailSender>().AddSingleton<IEmailTemplateRenderer, EmailTemplateRenderer>();
        services.AddScoped(_ => PostgresFixture.NewContext(cs)).AddScoped<StuckWorkRepair>().AddScoped<SendProcessor>();
        await using var provider = services.BuildServiceProvider();
        using var worker = ActivatorUtilities.CreateInstance<SendWorker>(provider);

        await worker.StartAsync(default);
        for (var i = 0; i < 100 && (await LoadAsync(cs, exhausted)).Status == "sending"; i++) await Task.Delay(100);
        await worker.StopAsync(default);

        Assert.Equal(("ready", 2), ((await LoadAsync(cs, stuck)).Status, await LinksAsync(cs, stuck)));
        Assert.Equal(("failed", 0), ((await LoadAsync(cs, exhausted)).Status, await LinksAsync(cs, exhausted)));
        Assert.Equal("sending", (await LoadAsync(cs, busy)).Status);
    }

    [Fact]
    public async Task Ready_email_older_than_three_hours_fails_and_releases_its_jobs_but_a_fresh_one_stays()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long stale, fresh;
        await using (var db = PostgresFixture.NewContext(cs))
        {
            stale = await SeedAsync(db, "ready", queuedAgo: TimeSpan.FromHours(4));
            fresh = await SeedAsync(db, "ready", queuedAgo: TimeSpan.FromHours(1));
        }

        await Service(cs).StartAsync(default);

        Assert.Equal("failed", (await LoadAsync(cs, stale)).Status);
        Assert.Equal(0, await LinksAsync(cs, stale));
        Assert.Equal("ready", (await LoadAsync(cs, fresh)).Status);
        Assert.Equal(2, await LinksAsync(cs, fresh));
    }

    [Fact]
    public async Task Stuck_email_that_is_also_stale_ends_up_failed_instead_of_being_sent_late()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long id;
        await using (var db = PostgresFixture.NewContext(cs))
            id = await SeedAsync(db, "sending", attempts: 1, lockedAgo: TimeSpan.FromMinutes(30), queuedAgo: TimeSpan.FromHours(4));

        await Service(cs).StartAsync(default);

        Assert.Equal("failed", (await LoadAsync(cs, id)).Status);
        Assert.Equal(0, await LinksAsync(cs, id));
    }

    [Fact]
    public async Task Sent_and_already_failed_emails_keep_their_job_links_and_a_second_run_changes_nothing()
    {
        var cs = await _pg.CreateDatabaseAsync();
        long sent, failedBefore, stuck;
        await using (var db = PostgresFixture.NewContext(cs))
        {
            sent = await SeedAsync(db, "sent", queuedAgo: TimeSpan.FromHours(10));
            failedBefore = await SeedAsync(db, "failed", queuedAgo: TimeSpan.FromHours(10));
            stuck = await SeedAsync(db, "sending", attempts: 5, lockedAgo: TimeSpan.FromMinutes(30));
        }

        await Service(cs).StartAsync(default);
        await Service(cs).StartAsync(default); // idempotent

        Assert.Equal("sent", (await LoadAsync(cs, sent)).Status);
        Assert.Equal(2, await LinksAsync(cs, sent));
        Assert.Equal("failed", (await LoadAsync(cs, failedBefore)).Status);
        Assert.Equal(2, await LinksAsync(cs, failedBefore));
        Assert.Equal("failed", (await LoadAsync(cs, stuck)).Status);
        Assert.Equal(0, await LinksAsync(cs, stuck));
    }
}
