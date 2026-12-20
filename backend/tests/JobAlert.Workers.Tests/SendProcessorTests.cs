using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace JobAlert.Workers.Tests;

[Collection(PostgresCollection.Name)]
public class SendProcessorTests
{
    private readonly PostgresFixture _pg;

    public SendProcessorTests(PostgresFixture pg) => _pg = pg;

    private sealed class FakeSender : IEmailSender
    {
        private readonly Queue<SendResult> _results = new();
        public List<OutgoingEmail> Sent { get; } = [];
        /// <summary>Called after each email, with the number sent so far.</summary>
        public Action<int>? OnSent { get; init; }
        public FakeSender Returns(SendResult r) { _results.Enqueue(r); return this; }

        public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct)
        {
            lock (Sent) Sent.Add(email);
            OnSent?.Invoke(Sent.Count);
            return Task.FromResult(_results.Count > 0 ? _results.Dequeue() : SendResult.Accepted());
        }
    }

    private static SendOptions Fast(Action<SendOptions>? tweak = null)
    {
        var o = new SendOptions { RatePerSec = 0 };
        tweak?.Invoke(o);
        return o;
    }

    private static SendProcessor Processor(
        AppDbContext db, FakeSender sender, SendOptions options, EmailOptions? email = null, UnsubscribeLinks? links = null) =>
        new(db,
            new EmailTemplateRenderer(new FakeTimeProvider(DateTimeOffset.UtcNow)),
            sender,
            Options.Create(options),
            Options.Create(email ?? new EmailOptions { FromAddress = "alerts@example.com", MessageIdDomain = "example.com" }),
            links ?? Links(),
            NullLogger<SendProcessor>.Instance);

    private static UnsubscribeLinks Links(string publicUrl = "https://fletchwisee.example") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = publicUrl,
            ["Jwt:Key"] = "a-test-signing-key-of-more-than-32-characters",
        }).Build());

    /// <summary>Seeds a user, a company, two jobs and a delivery. Returns the delivery id.</summary>
    private static async Task<long> SeedDeliveryAsync(
        AppDbContext db,
        Action<User>? user = null,
        Action<EmailDelivery>? delivery = null,
        string plan = "pro")
    {
        var u = new User
        {
            Id = Guid.NewGuid(), GoogleSub = Guid.NewGuid().ToString("N"),
            Email = $"{Guid.NewGuid():N}@example.com", FullName = "Sanket Sawant",
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        user?.Invoke(u);
        db.Users.Add(u);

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

        var d = new EmailDelivery
        {
            UserId = u.Id, SlotType = "morning", LocalDate = DateOnly.FromDateTime(DateTime.UtcNow),
            PlanCode = plan, JobCount = 2, TotalMatches = 2, Status = "ready",
            QueuedAt = DateTimeOffset.UtcNow, NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1),
        };
        delivery?.Invoke(d);
        db.EmailDeliveries.Add(d);
        await db.SaveChangesAsync();

        db.UserJobDeliveries.AddRange(jobs.Select((j, i) => new UserJobDelivery
        {
            UserId = u.Id, JobId = j.Id, DeliveryId = d.Id, Position = (short)(i + 1),
        }));
        await db.SaveChangesAsync();
        return d.Id;
    }

    private static Task<EmailDelivery> LoadAsync(string cs, long id)
    {
        var db = PostgresFixture.NewContext(cs);
        return db.EmailDeliveries.AsNoTracking().SingleAsync(d => d.Id == id);
    }

    private static Task<int> JobLinksAsync(string cs, long id)
    {
        var db = PostgresFixture.NewContext(cs);
        return db.UserJobDeliveries.CountAsync(x => x.DeliveryId == id);
    }

    [Fact]
    public async Task Stopping_the_app_gives_the_rest_of_the_batch_back()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        for (var i = 0; i < 4; i++) await SeedDeliveryAsync(db);
        using var stop = new CancellationTokenSource();
        var sender = new FakeSender { OnSent = count => { if (count == 2) stop.Cancel(); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Processor(db, sender, Fast(o => o.RatePerSec = 100)).ProcessBatchAsync(stop.Token));

        // The second email was out already, so it stays sent. The others wait, without a used attempt.
        var rows = await PostgresFixture.NewContext(cs).EmailDeliveries.ToListAsync();
        Assert.Equal(2, rows.Count(d => d.Status == "sent"));
        Assert.Equal(2, rows.Count(d => d is { Status: "ready", Attempts: 0, LockedAt: null }));

        // The next start sends them at once, and nobody gets an email twice.
        await using var db2 = PostgresFixture.NewContext(cs);
        var next = new FakeSender();
        Assert.Equal(2, (await Processor(db2, next, Fast()).ProcessBatchAsync(default)).Sent);
        Assert.Empty(sender.Sent.Select(e => e.ToAddress).Intersect(next.Sent.Select(e => e.ToAddress)));
    }

    [Fact]
    public async Task Accepted_email_is_marked_sent_with_its_message_id()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db);
        var sender = new FakeSender();

        var result = await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Equal(new SendBatchResult(1, 1, 0, 0), result);
        var d = await LoadAsync(cs, id);
        Assert.Equal("sent", d.Status);
        Assert.NotNull(d.SentAt);
        Assert.Null(d.LockedAt);
        Assert.Equal(1, d.Attempts);
        var mail = Assert.Single(sender.Sent);
        Assert.Equal(mail.MessageId, d.ProviderMessageId);
        Assert.Equal(MessageIdFactory.Create(id, d.UserId, "morning", d.LocalDate, "example.com"), mail.MessageId);
        Assert.Contains("automated email from Fletchwisee", mail.HtmlBody);
        // The one-click header and the footer link both lead back to this user.
        var token = new Uri(mail.OneClickUnsubscribeUrl!).Query.Split("token=")[1];
        Assert.StartsWith("https://fletchwisee.example/api/unsubscribe?token=", mail.OneClickUnsubscribeUrl);
        Assert.Equal(d.UserId, Links().Read(token));
        Assert.Contains($"https://fletchwisee.example/unsubscribe?token={token}", mail.HtmlBody);
        Assert.Contains($"https://fletchwisee.example/unsubscribe?token={token}", mail.TextBody);
    }

    [Fact]
    public async Task A_run_sends_everything_that_is_due_and_not_only_one_batch()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        for (var i = 0; i < 7; i++) await SeedDeliveryAsync(db);

        var result = await Processor(db, new FakeSender(), Fast(o => o.BatchSize = 3)).ProcessAllAsync(default);

        Assert.Equal(new SendBatchResult(7, 7, 0, 0), result);
    }

    [Fact]
    public async Task A_run_stops_after_a_batch_that_the_provider_did_not_take()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        for (var i = 0; i < 5; i++) await SeedDeliveryAsync(db);
        var sender = new FakeSender().Returns(SendResult.Transient("down")).Returns(SendResult.Transient("down"));

        var result = await Processor(db, sender, Fast(o => o.BatchSize = 2)).ProcessAllAsync(default);

        Assert.Equal(new SendBatchResult(2, 0, 2, 0), result);
        Assert.Equal(3, await db.EmailDeliveries.CountAsync(d => d.Attempts == 0)); // the others lost no attempt
    }

    [Fact]
    public async Task Near_the_daily_limit_emails_with_jobs_and_paid_plans_go_first()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var empty = await SeedDeliveryAsync(db, delivery: d => { d.JobCount = 0; d.TotalMatches = 0; d.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-9); });
        var free = await SeedDeliveryAsync(db, plan: "free", delivery: d => d.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-5));
        var pro = await SeedDeliveryAsync(db);

        await Processor(db, new FakeSender(), Fast(o => o.DailyLimit = 1)).ProcessAllAsync(default);
        Assert.Equal(("sent", "ready", "ready"), ((await LoadAsync(cs, pro)).Status, (await LoadAsync(cs, free)).Status, (await LoadAsync(cs, empty)).Status));

        await Processor(db, new FakeSender(), Fast(o => o.DailyLimit = 2)).ProcessAllAsync(default);
        Assert.Equal(("sent", "ready"), ((await LoadAsync(cs, free)).Status, (await LoadAsync(cs, empty)).Status));
    }

    [Fact]
    public async Task An_email_prepared_without_jobs_is_sent_and_tells_the_user_there_are_none()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, plan: "free", delivery: d => { d.JobCount = 0; d.TotalMatches = 0; });
        await db.UserJobDeliveries.ExecuteDeleteAsync();
        var sender = new FakeSender();

        var result = await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Equal(new SendBatchResult(1, 1, 0, 0), result);
        Assert.Equal("sent", (await LoadAsync(cs, id)).Status);
        var mail = Assert.Single(sender.Sent);
        Assert.Equal("No new jobs for your morning alert", mail.Subject);
        Assert.Contains("no new jobs this time", mail.HtmlBody);
        // The plan link comes from App:PublicUrl.
        Assert.Contains("href=\"https://fletchwisee.example/dashboard/plan\"", mail.HtmlBody);
    }

    [Fact]
    public async Task An_email_that_should_have_jobs_but_lost_them_still_fails()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db);
        await db.UserJobDeliveries.ExecuteDeleteAsync();
        var sender = new FakeSender();

        var result = await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Equal(new SendBatchResult(1, 0, 0, 1), result);
        Assert.Empty(sender.Sent);
        Assert.Equal(("failed", "Failed: delivery has no jobs"), ((await LoadAsync(cs, id)).Status, (await LoadAsync(cs, id)).Error));
    }

    [Fact]
    public async Task Without_the_site_address_nothing_is_sent_because_the_unsubscribe_link_would_break()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db);
        var sender = new FakeSender();

        var result = await Processor(db, sender, Fast(), links: Links(publicUrl: "")).ProcessBatchAsync(default);

        Assert.Equal(SendBatchResult.None, result);
        Assert.Empty(sender.Sent);
        Assert.Equal(("ready", 0), ((await LoadAsync(cs, id)).Status, (await LoadAsync(cs, id)).Attempts));
    }

    [Fact]
    public async Task Transient_error_goes_back_to_ready_with_a_later_time()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db);
        var sender = new FakeSender().Returns(SendResult.Transient("timeout"));

        var result = await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Equal(new SendBatchResult(1, 0, 1, 0), result);
        var d = await LoadAsync(cs, id);
        Assert.Equal("ready", d.Status);
        Assert.Equal(1, d.Attempts);
        Assert.Equal("timeout", d.Error);
        Assert.Null(d.LockedAt);
        Assert.True(d.NextAttemptAt > DateTimeOffset.UtcNow);
        Assert.Equal(2, await JobLinksAsync(cs, id));
    }

    [Fact]
    public async Task Last_allowed_attempt_fails_the_delivery_and_releases_the_jobs()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, delivery: d => d.Attempts = 4); // the claim makes it the 5th
        var sender = new FakeSender().Returns(SendResult.Transient("timeout"));

        var result = await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Equal(new SendBatchResult(1, 0, 0, 1), result);
        var d = await LoadAsync(cs, id);
        Assert.Equal("failed", d.Status);
        Assert.Equal(5, d.Attempts);
        Assert.Contains("Gave up after 5 attempts", d.Error);
        Assert.Equal(0, await JobLinksAsync(cs, id));
    }

    [Fact]
    public async Task Permanent_error_fails_at_once_and_releases_the_jobs()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db);
        var sender = new FakeSender().Returns(SendResult.Permanent("mailbox does not exist"));

        await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        var d = await LoadAsync(cs, id);
        Assert.Equal("failed", d.Status);
        Assert.Equal(1, d.Attempts);
        Assert.Equal(0, await JobLinksAsync(cs, id));
    }

    [Fact]
    public async Task Unsubscribed_user_is_dropped_without_sending()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, user: u => u.UnsubscribedAt = DateTimeOffset.UtcNow);
        var sender = new FakeSender();

        await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Empty(sender.Sent);
        var d = await LoadAsync(cs, id);
        Assert.Equal("failed", d.Status);
        Assert.Contains("unsubscribed", d.Error);
        Assert.Equal(0, await JobLinksAsync(cs, id));
    }

    [Fact]
    public async Task A_user_who_paused_alerts_is_dropped_without_sending()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, user: u => u.AlertsEnabled = false);
        var sender = new FakeSender();

        await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Empty(sender.Sent);
        Assert.Equal(("failed", "Dropped: user paused alerts"), ((await LoadAsync(cs, id)).Status, (await LoadAsync(cs, id)).Error));
        Assert.Equal(0, await JobLinksAsync(cs, id)); // the jobs can go out once alerts are on again
    }

    [Fact]
    public async Task Inactive_user_is_dropped_without_sending()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, user: u => u.IsActive = false);
        var sender = new FakeSender();

        await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Empty(sender.Sent);
        Assert.Equal("failed", (await LoadAsync(cs, id)).Status);
    }

    [Fact]
    public async Task Email_prepared_too_long_ago_is_dropped()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, delivery: d => d.QueuedAt = DateTimeOffset.UtcNow.AddHours(-4));
        var sender = new FakeSender();

        await Processor(db, sender, Fast()).ProcessBatchAsync(default);

        Assert.Empty(sender.Sent);
        var d = await LoadAsync(cs, id);
        Assert.Equal("failed", d.Status);
        Assert.Contains("3h ago", d.Error);
        Assert.Equal(0, await JobLinksAsync(cs, id));
    }

    [Fact]
    public async Task Unknown_plan_fails_permanently()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, plan: "gold");

        await Processor(db, new FakeSender(), Fast()).ProcessBatchAsync(default);

        Assert.Equal("failed", (await LoadAsync(cs, id)).Status);
        Assert.Equal(0, await JobLinksAsync(cs, id));
    }

    [Fact]
    public async Task Daily_limit_stops_claiming_and_uses_no_attempt()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await SeedDeliveryAsync(db, delivery: d => { d.Status = "sent"; d.SentAt = DateTimeOffset.UtcNow.AddHours(-1); });
        var waiting = await SeedDeliveryAsync(db);
        var sender = new FakeSender();

        var result = await Processor(db, sender, Fast(o => o.DailyLimit = 1)).ProcessBatchAsync(default);

        Assert.Equal(SendBatchResult.None, result);
        Assert.Empty(sender.Sent);
        var d = await LoadAsync(cs, waiting);
        Assert.Equal("ready", d.Status);
        Assert.Equal(0, d.Attempts);
    }

    [Fact]
    public async Task Only_the_remaining_quota_is_claimed()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await SeedDeliveryAsync(db, delivery: d => { d.Status = "sent"; d.SentAt = DateTimeOffset.UtcNow.AddHours(-1); });
        for (var i = 0; i < 3; i++) await SeedDeliveryAsync(db);
        var sender = new FakeSender();

        var result = await Processor(db, sender, Fast(o => o.DailyLimit = 3)).ProcessBatchAsync(default);

        Assert.Equal(2, result.Claimed);
        Assert.Equal(2, sender.Sent.Count);
    }

    [Fact]
    public async Task Rows_not_due_yet_are_not_claimed()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db, delivery: d => d.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(10));

        var result = await Processor(db, new FakeSender(), Fast()).ProcessBatchAsync(default);

        Assert.Equal(SendBatchResult.None, result);
        Assert.Equal("ready", (await LoadAsync(cs, id)).Status);
    }

    [Fact]
    public async Task Missing_sender_settings_leave_everything_untouched()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var id = await SeedDeliveryAsync(db);

        var result = await Processor(db, new FakeSender(), Fast(), new EmailOptions()).ProcessBatchAsync(default);

        Assert.Equal(SendBatchResult.None, result);
        Assert.Equal(0, (await LoadAsync(cs, id)).Attempts);
    }

    [Fact]
    public async Task Two_processors_never_claim_the_same_row()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using (var seed = PostgresFixture.NewContext(cs))
            for (var i = 0; i < 12; i++) await SeedDeliveryAsync(seed);

        var senderA = new FakeSender();
        var senderB = new FakeSender();
        await using var dbA = PostgresFixture.NewContext(cs);
        await using var dbB = PostgresFixture.NewContext(cs);

        await Task.WhenAll(
            Processor(dbA, senderA, Fast(o => o.BatchSize = 12)).ProcessBatchAsync(default),
            Processor(dbB, senderB, Fast(o => o.BatchSize = 12)).ProcessBatchAsync(default));

        var all = senderA.Sent.Concat(senderB.Sent).Select(m => m.MessageId).ToList();
        Assert.Equal(12, all.Count);
        Assert.Equal(12, all.Distinct().Count());
        await using var check = PostgresFixture.NewContext(cs);
        Assert.Equal(12, await check.EmailDeliveries.CountAsync(d => d.Status == "sent" && d.Attempts == 1));
    }
}
