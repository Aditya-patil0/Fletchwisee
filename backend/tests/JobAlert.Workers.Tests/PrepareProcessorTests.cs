using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Prepare;
using JobAlert.Workers.Recovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

[Collection(PostgresCollection.Name)]
public class PrepareProcessorTests(PostgresFixture pg) : IAsyncLifetime
{
    // Seeded by the InitCore migration.
    private const int Backend = 1;
    private const int Frontend = 2;
    private const short Service = 1;
    private const short Product = 2;
    private const short Free = 1;
    private const short Pro = 2;

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private string _cs = string.Empty;
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _cs = await pg.CreateDatabaseAsync();
        _db = PostgresFixture.NewContext(_cs);
        foreach (var type in new[] { Service, Product })
        {
            _db.Companies.Add(new Company
            {
                Name = $"Company {type}", AtsSlug = $"company-{type}", CompanyTypeId = type, CreatedAt = Now, UpdatedAt = Now,
            });
        }
        await _db.SaveChangesAsync();
    }

    public Task DisposeAsync() => _db.DisposeAsync().AsTask();

    private static PrepareProcessor Processor(AppDbContext db, PrepareOptions? options = null) =>
        new(db, Options.Create(options ?? new PrepareOptions()), NullLogger<PrepareProcessor>.Instance);

    private Task<PrepareBatchResult> RunAsync(PrepareOptions? options = null) => Processor(_db, options).ProcessBatchAsync(default);

    /// <summary>Adds a user who follows backend roles at product companies, with one slot that is due.</summary>
    private async Task<User> AddUserAsync(
        short plan = Pro, Action<User>? user = null, Action<UserPreferences>? preferences = null, string[]? slots = null)
    {
        var u = new User
        {
            Id = Guid.NewGuid(), GoogleSub = Guid.NewGuid().ToString("N"), Email = $"{Guid.NewGuid():N}@example.com",
            PlanId = plan, OnboardingCompleted = true, CreatedAt = Now, UpdatedAt = Now,
        };
        user?.Invoke(u);
        _db.Users.Add(u);
        _db.UserRoles.Add(new UserRole { UserId = u.Id, RoleId = Backend });
        _db.UserCompanyTypes.Add(new UserCompanyType { UserId = u.Id, CompanyTypeId = Product });
        if (preferences is not null)
        {
            var p = new UserPreferences { UserId = u.Id, CreatedAt = Now, UpdatedAt = Now };
            preferences(p);
            _db.UserPreferences.Add(p);
        }
        foreach (var slot in slots ?? ["morning"])
        {
            _db.NotificationSchedules.Add(new NotificationSchedule
            {
                UserId = u.Id, SlotType = slot, LocalTime = new TimeOnly(7, 30), Status = "pending",
                NextRunAt = DateTimeOffset.UtcNow.AddMinutes(-1), CreatedAt = Now, UpdatedAt = Now,
            });
        }
        await _db.SaveChangesAsync();
        return u;
    }

    /// <summary>Adds a job at a product company that matches the backend role.</summary>
    private async Task<long> AddJobAsync(
        string title = "Backend Engineer", double hoursAgo = 1, short companyType = Product, int[]? roles = null,
        string? location = "Pune, India", string workMode = "onsite", bool active = true,
        string[]? countries = null)
    {
        var job = new Job
        {
            CompanyId = await _db.Companies.Where(c => c.CompanyTypeId == companyType).Select(c => c.Id).SingleAsync(),
            ExternalId = Guid.NewGuid().ToString("N"), Title = title, Location = location, WorkMode = workMode, RemoteCountries = countries ?? [],
            Url = "https://example.com/job", IsActive = active,
            FirstSeenAt = Now.AddHours(-hoursAgo), LastSeenAt = Now,
        };
        _db.Jobs.Add(job);
        await _db.SaveChangesAsync();
        _db.JobRoleMatches.AddRange((roles ?? [Backend]).Select(r => new JobRoleMatch { JobId = job.Id, RoleId = r }));
        await _db.SaveChangesAsync();
        return job.Id;
    }

    private Task<List<long>> SentJobsAsync(Guid userId) =>
        _db.UserJobDeliveries.AsNoTracking().Where(d => d.UserId == userId)
            .OrderBy(d => d.DeliveryId).ThenBy(d => d.Position).Select(d => d.JobId).ToListAsync();

    private Task<NotificationSchedule> SlotAsync(Guid userId) =>
        _db.NotificationSchedules.AsNoTracking().SingleAsync(s => s.UserId == userId);

    /// <summary>A company that a job search API brought: nobody has said yet what type it is.</summary>
    [Fact]
    public async Task A_job_of_a_company_of_unknown_type_goes_to_every_user_with_the_role()
    {
        _db.Companies.Add(new Company
        {
            Name = "Found Ltd", AtsType = Company.FromApi, AtsSlug = "found", CompanyTypeId = CompanyType.OtherId, CreatedAt = Now, UpdatedAt = Now,
        });
        await _db.SaveChangesAsync();
        var job = await AddJobAsync(companyType: CompanyType.OtherId);
        await AddJobAsync(companyType: Service); // a known type the user did not choose
        var user = await AddUserAsync();

        await RunAsync();

        Assert.Equal([job], await SentJobsAsync(user.Id));
    }

    /// <summary>Lets the same slot be prepared a second time today.</summary>
    private Task FreeSlotAsync() =>
        _db.EmailDeliveries.ExecuteUpdateAsync(s => s.SetProperty(d => d.SlotType, "evening"));

    /// <summary>A user whose row always fails: an empty (null) location cannot be matched.</summary>
    private Task<User> AddBadUserAsync() => AddUserAsync(preferences: p => p.PreferredLocations = [null!]);

    /// <summary>Makes the user's slots due again, as W1 does for the next slot or day.</summary>
    private Task MakeDueAsync(DateTimeOffset? at = null) =>
        _db.NotificationSchedules.ExecuteUpdateAsync(set => set
            .SetProperty(s => s.Status, "pending")
            .SetProperty(s => s.Attempts, (short)0)
            .SetProperty(s => s.NextRunAt, at ?? DateTimeOffset.UtcNow.AddMinutes(-1)));

    [Fact]
    public async Task Prepares_one_email_with_the_newest_jobs_first()
    {
        var user = await AddUserAsync();
        var older = await AddJobAsync(hoursAgo: 5);
        var newer = await AddJobAsync(hoursAgo: 1, roles: [Backend, Frontend]); // two roles, still one job

        var result = await RunAsync();

        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0), result);
        Assert.Equal([newer, older], await SentJobsAsync(user.Id));
        var email = await _db.EmailDeliveries.AsNoTracking().SingleAsync();
        Assert.Equal("ready", email.Status);
        Assert.Equal("pro", email.PlanCode);
        Assert.Equal("morning", email.SlotType);
        Assert.Equal((2, 2, 0), (email.JobCount, email.TotalMatches, email.Attempts));
        Assert.NotNull(email.NextAttemptAt);
        var slot = await SlotAsync(user.Id);
        Assert.Equal(email.ScheduleId, slot.Id);
        Assert.Equal("idle", slot.Status);
        Assert.Null(slot.NextRunAt);
        Assert.Null(slot.LockedAt);
    }

    [Fact]
    public async Task An_on_demand_request_is_prepared_like_a_slot_and_a_later_slot_does_not_repeat_its_jobs()
    {
        var user = await AddUserAsync(slots: [NotificationSchedule.OnDemand]);
        var job = await AddJobAsync();

        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0), await RunAsync());
        var email = await _db.EmailDeliveries.AsNoTracking().SingleAsync();
        Assert.Equal(NotificationSchedule.OnDemand, email.SlotType);
        Assert.Equal([job], await SentJobsAsync(user.Id));

        // The morning slot later the same day finds nothing new.
        _db.NotificationSchedules.Add(new NotificationSchedule
        {
            UserId = user.Id, SlotType = "morning", LocalTime = new TimeOnly(7, 30), Status = "pending",
            NextRunAt = DateTimeOffset.UtcNow.AddMinutes(-1), CreatedAt = Now, UpdatedAt = Now,
        });
        await _db.SaveChangesAsync();

        // Nothing is new, so the morning email only says so. It repeats none of the on-demand jobs.
        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0, Empty: 1), await RunAsync());
        Assert.Equal([job], await SentJobsAsync(user.Id));
        Assert.Equal(0, (await _db.EmailDeliveries.AsNoTracking().SingleAsync(e => e.SlotType == "morning")).JobCount);
    }

    [Fact]
    public async Task Leaves_out_jobs_that_do_not_fit_the_user()
    {
        var user = await AddUserAsync();
        await AddJobAsync(roles: [Frontend]);
        await AddJobAsync(companyType: Service);
        await AddJobAsync(active: false);
        await AddJobAsync(hoursAgo: 49); // older than CutoffHours

        // With the option off, a user without a matching job gets no email at all.
        Assert.Equal(new PrepareBatchResult(1, 0, 1, 0, 0, 0), await RunAsync(new PrepareOptions { SendWhenNoJobs = false }));

        Assert.False(await _db.EmailDeliveries.AnyAsync());
        Assert.Equal("idle", (await SlotAsync(user.Id)).Status);
    }

    [Fact]
    public async Task Jobs_of_a_company_that_is_switched_off_are_not_sent()
    {
        await AddUserAsync();
        await AddJobAsync();
        await _db.Companies.ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));

        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0, Empty: 1), await RunAsync());
    }

    [Fact]
    public async Task The_worker_takes_over_a_row_that_a_crash_left_behind()
    {
        var user = await AddUserAsync();
        var busy = await AddUserAsync();
        var job = await AddJobAsync();
        Task LockAsync(User u, int minutesAgo) => _db.NotificationSchedules.Where(s => s.UserId == u.Id).ExecuteUpdateAsync(set => set
            .SetProperty(s => s.Status, "processing").SetProperty(s => s.Attempts, (short)1)
            .SetProperty(s => s.LockedAt, DateTimeOffset.UtcNow.AddMinutes(-minutesAgo)));
        await LockAsync(user, 16);
        await LockAsync(busy, 14); // maybe another instance
        var services = new ServiceCollection().AddLogging();
        services.AddOptions<RecoveryOptions>();
        services.AddOptions<PrepareOptions>();
        services.AddScoped(_ => PostgresFixture.NewContext(_cs)).AddScoped<StuckWorkRepair>().AddScoped<PrepareProcessor>();
        await using var provider = services.BuildServiceProvider();
        using var worker = ActivatorUtilities.CreateInstance<PrepareWorker>(provider);

        await worker.StartAsync(default);
        for (var i = 0; i < 100 && (await SlotAsync(user.Id)).Status != "idle"; i++) await Task.Delay(100);
        await worker.StopAsync(default);

        Assert.Equal([job], await SentJobsAsync(user.Id));
        Assert.Equal("processing", (await SlotAsync(busy.Id)).Status);
    }

    [Fact]
    public async Task Tells_the_user_when_there_is_no_new_job()
    {
        var user = await AddUserAsync();
        await AddJobAsync(roles: [Frontend]); // not one of the user's roles

        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0, Empty: 1), await RunAsync());

        var email = await _db.EmailDeliveries.AsNoTracking().SingleAsync();
        Assert.Equal(("ready", 0, 0), (email.Status, (int)email.JobCount, (int)email.TotalMatches));
        Assert.Empty(await SentJobsAsync(user.Id));
        Assert.Equal("idle", (await SlotAsync(user.Id)).Status);
    }

    [Fact]
    public async Task An_email_without_jobs_is_prepared_once_for_a_slot_and_day()
    {
        await AddUserAsync();
        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0, Empty: 1), await RunAsync());

        await MakeDueAsync();

        Assert.Equal(new PrepareBatchResult(1, 0, 0, 0, 1, 0), await RunAsync());
        Assert.Equal(1, await _db.EmailDeliveries.CountAsync());
    }

    [Fact]
    public async Task Applies_the_optional_filters()
    {
        var user = await AddUserAsync(preferences: p =>
        {
            p.WorkModes = ["remote", "hybrid"];
            p.PreferredLocations = ["Pune, Maharashtra"];
            p.ExcludedKeywords = ["Senior", " "]; // a blank entry must not exclude everything
        });
        var hybrid = await AddJobAsync(hoursAgo: 1, workMode: "hybrid", location: "PUNE, India");
        var remote = await AddJobAsync(hoursAgo: 2, workMode: "remote", location: "Anywhere"); // the city does not matter
        var notSaid = await AddJobAsync(hoursAgo: 3, workMode: "unknown");
        await AddJobAsync(workMode: "onsite");
        await AddJobAsync(workMode: "hybrid", location: "Delhi");
        await AddJobAsync(workMode: "hybrid", location: null);
        await AddJobAsync(workMode: "hybrid", title: "SENIOR Backend Engineer");

        await RunAsync();

        Assert.Equal([hybrid, remote, notSaid], await SentJobsAsync(user.Id));
    }

    [Theory]
    [InlineData(null)] // no country given: India
    [InlineData("IN")]
    public async Task A_remote_job_must_be_open_to_the_users_country(string? country)
    {
        // With and without a city the rule is the same.
        var pune = await AddUserAsync(user: u => u.PhoneCountry = country, preferences: p => p.PreferredLocations = ["Pune, Maharashtra"]);
        var remoteOnly = await AddUserAsync(user: u => u.PhoneCountry = country, preferences: p => p.WorkModes = ["remote"]);
        var american = await AddUserAsync(user: u => u.PhoneCountry = "US", preferences: p => p.WorkModes = ["remote"]);
        var anywhere = await AddJobAsync(hoursAgo: 1, workMode: "remote", location: "Remote");
        var india = await AddJobAsync(hoursAgo: 2, workMode: "remote", location: "Remote - India", countries: ["IN"]);
        var us = await AddJobAsync(hoursAgo: 3, workMode: "remote", location: "Remote - US", countries: ["US"]);

        await RunAsync();

        Assert.Equal([anywhere, india], await SentJobsAsync(pune.Id));
        Assert.Equal([anywhere, india], await SentJobsAsync(remoteOnly.Id));
        Assert.Equal([anywhere, us], await SentJobsAsync(american.Id));
    }

    [Fact]
    public async Task Free_plan_gets_three_jobs_and_the_full_count()
    {
        var user = await AddUserAsync(Free);
        var jobs = new List<long>();
        for (var i = 1; i <= 6; i++) jobs.Add(await AddJobAsync(hoursAgo: i));

        await RunAsync();

        Assert.Equal(jobs.Take(3), await SentJobsAsync(user.Id));
        var email = await _db.EmailDeliveries.SingleAsync();
        Assert.Equal((3, 6), (email.JobCount, email.TotalMatches));
    }

    [Fact]
    public async Task An_email_has_at_most_the_configured_number_of_jobs_and_the_next_one_has_the_rest()
    {
        var user = await AddUserAsync();
        var jobs = new List<long>();
        for (var i = 1; i <= 5; i++) jobs.Add(await AddJobAsync(hoursAgo: i));
        var options = new PrepareOptions { MaxJobsPerEmail = 3 };

        await RunAsync(options);
        var email = await _db.EmailDeliveries.AsNoTracking().SingleAsync();
        Assert.Equal((3, 5), (email.JobCount, email.TotalMatches));
        await FreeSlotAsync();
        await MakeDueAsync();
        await RunAsync(options);

        Assert.Equal(jobs, await SentJobsAsync(user.Id));
    }

    [Fact]
    public async Task A_state_finds_its_cities_and_an_excluded_word_only_whole_words()
    {
        var user = await AddUserAsync(preferences: p =>
        {
            p.PreferredLocations = ["Karnataka"];
            p.ExcludedKeywords = ["intern"];
        });
        var bengaluru = await AddJobAsync(hoursAgo: 1, location: "Bengaluru, India", title: "International Backend Engineer");
        var bangalore = await AddJobAsync(hoursAgo: 2, location: "Bangalore");
        await AddJobAsync(location: "Pune, India");
        await AddJobAsync(location: "Bengaluru, India", title: "Backend Engineer Intern");

        await RunAsync();

        Assert.Equal([bengaluru, bangalore], await SentJobsAsync(user.Id));
    }

    [Fact]
    public async Task Next_email_has_every_recent_job_that_was_not_sent_yet()
    {
        var user = await AddUserAsync();
        var first = await AddJobAsync(hoursAgo: 3);
        var otherRole = await AddJobAsync(hoursAgo: 4, roles: [Frontend]);
        await RunAsync();

        var newer = await AddJobAsync(hoursAgo: 1);
        var storedLate = await AddJobAsync(hoursAgo: 5); // first seen before the job that was already sent
        _db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = Frontend }); // the user now follows this role too
        await _db.SaveChangesAsync();
        await FreeSlotAsync();
        await MakeDueAsync();
        await RunAsync();

        Assert.Equal([first, newer, otherRole, storedLate], await SentJobsAsync(user.Id));
    }

    [Fact]
    public async Task One_job_list_serves_a_run_until_a_later_slot_is_due()
    {
        var processor = Processor(_db);
        await AddUserAsync();
        var first = await AddJobAsync(hoursAgo: 2);
        await processor.ProcessBatchAsync(default);

        // Was due before the list was loaded, so the list is used again and does not have the new job.
        var second = await AddJobAsync(hoursAgo: 1);
        var sameRun = await AddUserAsync();
        await processor.ProcessBatchAsync(default);
        Assert.Equal([first], await SentJobsAsync(sameRun.Id));

        // Became due later, as when W1 plans a slot during the run, so the jobs are loaded again.
        var plannedLater = await AddUserAsync();
        await _db.NotificationSchedules.Where(s => s.UserId == plannedLater.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextRunAt, DateTimeOffset.UtcNow));
        await processor.ProcessBatchAsync(default);
        Assert.Equal([second, first], await SentJobsAsync(plannedLater.Id));
    }

    [Fact]
    public async Task Same_slot_and_day_is_prepared_only_once()
    {
        var user = await AddUserAsync();
        var first = await AddJobAsync(hoursAgo: 3);
        await RunAsync();
        await AddJobAsync(hoursAgo: 1);
        await MakeDueAsync();

        Assert.Equal(new PrepareBatchResult(1, 0, 0, 0, 1, 0), await RunAsync());

        Assert.Equal([first], await SentJobsAsync(user.Id));
        Assert.Equal("idle", (await SlotAsync(user.Id)).Status);
    }

    [Fact]
    public async Task Two_due_slots_of_one_user_never_send_a_job_twice()
    {
        var user = await AddUserAsync(slots: ["morning", "afternoon"]);
        var job = await AddJobAsync();

        // The first slot gets the job. The second finds nothing new and only says so.
        Assert.Equal(new PrepareBatchResult(2, 2, 0, 0, 0, 0, Empty: 1), await RunAsync());

        Assert.Equal([job], await SentJobsAsync(user.Id));
    }

    [Fact]
    public async Task Local_date_is_the_day_of_the_slot_in_the_users_timezone()
    {
        var user = await AddUserAsync(user: u => u.Timezone = "Pacific/Kiritimati"); // UTC+14
        await AddJobAsync();
        var yesterdayNoonUtc = new DateTimeOffset(Now.UtcDateTime.Date.AddDays(-1).AddHours(12), TimeSpan.Zero);
        await MakeDueAsync(yesterdayNoonUtc);

        await RunAsync();

        // 12:00 UTC yesterday is 02:00 today on Kiritimati.
        Assert.Equal(DateOnly.FromDateTime(Now.UtcDateTime), (await _db.EmailDeliveries.SingleAsync(d => d.UserId == user.Id)).LocalDate);
    }

    [Fact]
    public async Task An_unknown_timezone_counts_as_india()
    {
        var user = await AddUserAsync(user: u => u.Timezone = "Nowhere/City");
        await AddJobAsync();
        var lateYesterdayUtc = new DateTimeOffset(Now.UtcDateTime.Date.AddDays(-1).AddHours(20), TimeSpan.Zero);
        await MakeDueAsync(lateYesterdayUtc);

        Assert.Equal(new PrepareBatchResult(1, 1, 0, 0, 0, 0), await RunAsync());

        // 20:00 UTC yesterday is 01:30 today in India.
        Assert.Equal(DateOnly.FromDateTime(Now.UtcDateTime), (await _db.EmailDeliveries.SingleAsync(d => d.UserId == user.Id)).LocalDate);
    }

    [Fact]
    public async Task Users_who_should_not_get_email_are_skipped()
    {
        await AddUserAsync(user: u => u.IsActive = false);
        await AddUserAsync(user: u => u.AlertsEnabled = false);
        await AddUserAsync(user: u => u.UnsubscribedAt = Now);
        await AddJobAsync();

        Assert.Equal(new PrepareBatchResult(3, 0, 0, 3, 0, 0), await RunAsync());

        Assert.False(await _db.EmailDeliveries.AnyAsync());
        Assert.Equal(3, await _db.NotificationSchedules.CountAsync(s => s.Status == "idle"));
    }

    [Fact]
    public async Task One_bad_row_is_retried_without_stopping_the_others()
    {
        var bad = await AddBadUserAsync(); // makes the whole batch fail
        var good = await AddUserAsync();
        var job = await AddJobAsync();

        Assert.Equal(new PrepareBatchResult(2, 1, 0, 0, 0, 1), await RunAsync());

        Assert.Equal([job], await SentJobsAsync(good.Id));
        Assert.Empty(await SentJobsAsync(bad.Id));
        var slot = await SlotAsync(bad.Id);
        Assert.Equal(("pending", 1), (slot.Status, slot.Attempts));
        Assert.NotNull(slot.LastError);
        Assert.InRange(slot.NextRunAt!.Value, DateTimeOffset.UtcNow.AddSeconds(30), DateTimeOffset.UtcNow.AddSeconds(90));
    }

    [Fact]
    public async Task Last_attempt_marks_the_row_failed()
    {
        var bad = await AddBadUserAsync();
        await AddJobAsync();
        await _db.NotificationSchedules.ExecuteUpdateAsync(s => s.SetProperty(x => x.Attempts, (short)2));

        await RunAsync();

        var slot = await SlotAsync(bad.Id);
        Assert.Equal(("failed", 3), (slot.Status, slot.Attempts));
        Assert.Null(slot.LockedAt);
    }

    [Fact]
    public async Task Only_due_rows_are_claimed_up_to_the_batch_size()
    {
        for (var i = 0; i < 3; i++) await AddUserAsync();
        var later = await AddUserAsync();
        await _db.NotificationSchedules.Where(s => s.UserId == later.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextRunAt, DateTimeOffset.UtcNow.AddHours(1)));

        var options = new PrepareOptions { BatchSize = 2 };
        Assert.Equal(2, (await RunAsync(options)).Claimed);
        Assert.Equal(1, (await RunAsync(options)).Claimed);
        Assert.Equal(0, (await RunAsync(options)).Claimed);
        Assert.Equal("pending", (await SlotAsync(later.Id)).Status);
    }

    [Fact]
    public async Task Shutdown_gives_the_rows_and_their_attempt_back()
    {
        var user = await AddUserAsync();
        var job = await AddJobAsync();
        // Inserts the same user and job without committing, so the run has to wait until it is cancelled.
        await using var blocker = PostgresFixture.NewContext(_cs);
        await using var tx = await blocker.Database.BeginTransactionAsync();
        var other = new EmailDelivery
        {
            UserId = user.Id, SlotType = "evening", LocalDate = new DateOnly(2026, 1, 1), PlanCode = "pro",
        };
        blocker.EmailDeliveries.Add(other);
        await blocker.SaveChangesAsync();
        blocker.UserJobDeliveries.Add(new UserJobDelivery { UserId = user.Id, JobId = job, DeliveryId = other.Id, Position = 1 });
        await blocker.SaveChangesAsync();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Processor(_db).ProcessBatchAsync(stop.Token));

        await tx.RollbackAsync();
        var slot = await SlotAsync(user.Id);
        Assert.Equal(("pending", 0), (slot.Status, slot.Attempts));
        Assert.Null(slot.LockedAt);
        Assert.False(await _db.EmailDeliveries.AnyAsync());
    }

    [Fact]
    public async Task Two_processors_never_prepare_the_same_row()
    {
        for (var i = 0; i < 20; i++) await AddUserAsync();
        await AddJobAsync();
        await using var dbA = PostgresFixture.NewContext(_cs);
        await using var dbB = PostgresFixture.NewContext(_cs);

        var results = await Task.WhenAll(
            Processor(dbA, new PrepareOptions { BatchSize = 15 }).ProcessBatchAsync(default),
            Processor(dbB, new PrepareOptions { BatchSize = 15 }).ProcessBatchAsync(default));
        var rest = await RunAsync(); // nothing should be left, but the order is up to the two

        Assert.Equal(20, results.Sum(r => r.Prepared) + rest.Prepared);
        Assert.Equal(20, await _db.EmailDeliveries.CountAsync());
        Assert.Equal(0, results.Sum(r => r.Errors + r.Duplicates));
    }
}
