using Microsoft.Extensions.DependencyInjection;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Fetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

[Collection(PostgresCollection.Name)]
public class FetchProcessorTests
{
    private readonly PostgresFixture _pg;

    public FetchProcessorTests(PostgresFixture pg) => _pg = pg;

    private sealed class FakeSource : IJobSource
    {
        private readonly Dictionary<string, JobSourceResult> _results = new();
        private int _inFlight;
        public int MaxInFlight;
        public int Calls;
        public TaskCompletionSource? Gate;
        public TaskCompletionSource Entered { get; } = new();
        public TimeSpan Latency = TimeSpan.Zero;
        public string? WaitForCancelExcept;
        public int Cancelled;
        public Action<string>? OnReturn;

        public FakeSource Returns(string slug, params FetchedJob[] jobs) { _results[slug] = JobSourceResult.Success(jobs); return this; }
        public FakeSource Fails(string slug, string error = "boom") { _results[slug] = JobSourceResult.Fail(JobSourceFailure.ServerError, error); return this; }

        public async Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            var now = Interlocked.Increment(ref _inFlight);
            lock (this) MaxInFlight = Math.Max(MaxInFlight, now);
            Entered.TrySetResult();
            try
            {
                if (WaitForCancelExcept is not null && company.AtsSlug != WaitForCancelExcept)
                {
                    try { await Task.Delay(Timeout.Infinite, ct); }
                    catch (OperationCanceledException) { Interlocked.Increment(ref Cancelled); throw; }
                }
                if (Gate is not null) await Gate.Task;
                if (Latency > TimeSpan.Zero) await Task.Delay(Latency, ct);
                var result = _results.TryGetValue(company.AtsSlug, out var r) ? r : JobSourceResult.Success([]);
                OnReturn?.Invoke(company.AtsSlug);
                return result;
            }
            finally { Interlocked.Decrement(ref _inFlight); }
        }
    }

    private static FetchedJob Job(string id, string title = "Backend Engineer", DateTimeOffset? posted = null) =>
        new(id, title, "Pune", null, $"https://example.com/{id}", "desc", posted ?? DateTimeOffset.UtcNow.AddHours(-1), "onsite");

    private static FetchProcessor Processor(AppDbContext db, FakeSource source, Action<FetchOptions>? tweak = null)
    {
        var o = new FetchOptions { DelayMs = 0 };
        tweak?.Invoke(o);
        return new FetchProcessor(db, source, Options.Create(o), NullLogger<FetchProcessor>.Instance);
    }

    private static async Task<Company> AddCompanyAsync(AppDbContext db, string slug, bool fetchedBefore = true, bool active = true)
    {
        var c = new Company
        {
            Name = slug, AtsSlug = slug, CompanyTypeId = 2, IsActive = active,
            LastFetchedAt = fetchedBefore ? DateTimeOffset.UtcNow.AddDays(-1) : null,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        db.Companies.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    private static async Task<(User User, NotificationSchedule Row)> AddUserAsync(
        AppDbContext db, string slot = "morning", string time = "08:00", string status = "idle",
        Action<User>? tweak = null, bool enabled = true)
    {
        var u = new User
        {
            Id = Guid.NewGuid(), GoogleSub = Guid.NewGuid().ToString("N"), Email = $"{Guid.NewGuid():N}@example.com",
            OnboardingCompleted = true, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        tweak?.Invoke(u);
        db.Users.Add(u);
        var row = new NotificationSchedule
        {
            UserId = u.Id, SlotType = slot, LocalTime = TimeOnly.Parse(time), IsEnabled = enabled, Status = status,
            NextRunAt = status == "pending" ? DateTimeOffset.UtcNow : null,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        db.NotificationSchedules.Add(row);
        await db.SaveChangesAsync();
        return (u, row);
    }

    private static Task<NotificationSchedule> ScheduleAsync(string cs, long id) =>
        PostgresFixture.NewContext(cs).NotificationSchedules.AsNoTracking().SingleAsync(s => s.Id == id);

    [Fact]
    public async Task New_jobs_are_inserted_and_a_second_run_does_not_duplicate_them()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var company = await AddCompanyAsync(db, "acme");
        var source = new FakeSource().Returns("acme", Job("1"), Job("2"), Job("2"));

        var first = await Processor(db, source).RunSlotAsync("morning", default);
        var firstSeen = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().OrderBy(j => j.ExternalId).ToListAsync();
        var second = await Processor(db, source).RunSlotAsync("morning", default);
        var after = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().OrderBy(j => j.ExternalId).ToListAsync();

        Assert.Equal(new FetchRunResult("morning", "success", 1, 0, 2, 2, 0), first);
        Assert.Equal(0, second.JobsNew);
        Assert.Equal(2, second.JobsSeen);
        Assert.Equal(2, after.Count);
        Assert.Equal(firstSeen.Select(j => j.FirstSeenAt), after.Select(j => j.FirstSeenAt));
        Assert.True(after.All(j => j.LastSeenAt > j.FirstSeenAt));
        Assert.Equal(company.Id, after[0].CompanyId);
    }

    [Fact]
    public async Task A_changed_job_is_refreshed_and_a_returning_job_is_reactivated()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        await Processor(db, new FakeSource().Returns("acme", Job("1", "Old title"))).RunSlotAsync("morning", default);
        await Processor(db, new FakeSource().Returns("acme")).RunSlotAsync("morning", default);
        Assert.False((await PostgresFixture.NewContext(cs).Jobs.SingleAsync()).IsActive);

        var result = await Processor(db, new FakeSource().Returns("acme", Job("1", "New title"))).RunSlotAsync("morning", default);

        var job = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().SingleAsync();
        Assert.Equal("New title", job.Title);
        Assert.True(job.IsActive);
        Assert.Equal(0, result.JobsNew);
    }

    [Fact]
    public async Task Jobs_that_vanish_become_inactive_only_when_the_fetch_worked()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "good");
        await AddCompanyAsync(db, "bad");
        await Processor(db, new FakeSource().Returns("good", Job("g1"), Job("g2")).Returns("bad", Job("b1"))).RunSlotAsync("morning", default);

        await Processor(db, new FakeSource().Returns("good", Job("g1")).Fails("bad")).RunSlotAsync("morning", default);

        var jobs = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().ToDictionaryAsync(j => j.ExternalId, j => j.IsActive);
        Assert.True(jobs["g1"]);
        Assert.False(jobs["g2"]);
        Assert.True(jobs["b1"]); // its fetch failed, so nothing is deactivated
    }

    [Fact]
    public async Task One_failing_company_does_not_stop_the_run()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "good");
        await AddCompanyAsync(db, "bad");
        var source = new FakeSource().Returns("good", Job("1")).Fails("bad", "Greenhouse answered 503");

        var result = await Processor(db, source).RunSlotAsync("morning", default);

        Assert.Equal("partial", result.Status);
        Assert.Equal(1, result.CompaniesFailed);
        var read = PostgresFixture.NewContext(cs);
        var companies = await read.Companies.AsNoTracking().ToDictionaryAsync(c => c.AtsSlug);
        Assert.Equal("ok", companies["good"].LastFetchStatus);
        Assert.Equal(0, companies["good"].ConsecutiveFailures);
        Assert.Equal("failed", companies["bad"].LastFetchStatus);
        Assert.Equal(1, companies["bad"].ConsecutiveFailures);
        Assert.Equal("Greenhouse answered 503", companies["bad"].LastError);
        var run = await read.FetchRuns.AsNoTracking().SingleAsync();
        Assert.Equal("partial", run.Status);
        Assert.NotNull(run.FinishedAt);
        Assert.Equal((2, 1, 1, 1), (run.CompaniesTotal, run.CompaniesFailed, run.JobsSeen, run.JobsNew));
        Assert.Contains("bad: Greenhouse answered 503", run.ErrorSummary);
    }

    [Fact]
    public async Task A_success_after_failures_resets_the_failure_count()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        for (var i = 0; i < 2; i++) await Processor(db, new FakeSource().Fails("acme")).RunSlotAsync("morning", default);
        Assert.Equal(2, (await PostgresFixture.NewContext(cs).Companies.SingleAsync()).ConsecutiveFailures);

        await Processor(db, new FakeSource().Returns("acme")).RunSlotAsync("morning", default);

        var c = await PostgresFixture.NewContext(cs).Companies.AsNoTracking().SingleAsync();
        Assert.Equal((short)0, c.ConsecutiveFailures);
        Assert.Equal("ok", c.LastFetchStatus);
        Assert.Null(c.LastError);
    }

    [Fact]
    public async Task When_every_company_fails_the_run_fails_and_the_slot_is_not_planned()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "a");
        await AddCompanyAsync(db, "b");
        var (_, row) = await AddUserAsync(db);

        var result = await Processor(db, new FakeSource().Fails("a").Fails("b")).RunSlotAsync("morning", default);

        Assert.Equal("failed", result.Status);
        Assert.Equal(0, result.UsersPlanned);
        Assert.Equal("idle", (await ScheduleAsync(cs, row.Id)).Status);
        Assert.Equal("failed", (await PostgresFixture.NewContext(cs).FetchRuns.SingleAsync()).Status);
    }

    [Fact]
    public async Task Inactive_companies_are_not_fetched()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "live");
        await AddCompanyAsync(db, "off", active: false);
        var source = new FakeSource();

        var result = await Processor(db, source).RunSlotAsync("morning", default);

        Assert.Equal(1, source.Calls);
        Assert.Equal(1, result.Companies);
    }

    [Fact]
    public async Task Old_jobs_are_stored_as_already_old_so_they_are_never_sent_as_new()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "new", fetchedBefore: false);
        var posted = DateTimeOffset.UtcNow.AddDays(-10);
        var undated = new FetchedJob("nodate", "T", null, null, "https://e.com/n", null, null, "unknown");
        var source = new FakeSource().Returns("new", Job("fresh"), Job("old", posted: posted), undated);

        // First fetch: the old job is stored but backdated, the job without a date is left out.
        var first = await Processor(db, source).RunSlotAsync("morning", default);
        var run = await PostgresFixture.NewContext(cs).FetchRuns.AsNoTracking().SingleAsync();
        var jobs = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().ToDictionaryAsync(j => j.ExternalId);

        Assert.Equal(2, first.JobsNew);
        Assert.Equal(["fresh", "old"], jobs.Keys.Order());
        Assert.True(jobs["fresh"].FirstSeenAt >= run.StartedAt, "a fresh job is new");
        Assert.Equal(posted, jobs["old"].FirstSeenAt, TimeSpan.FromSeconds(1));
        Assert.Equal(posted, jobs["old"].PostedAt!.Value, TimeSpan.FromSeconds(1));

        // Second fetch: the company has been fetched, so the undated job is stored now. It is the only new one.
        var second = await Processor(db, source).RunSlotAsync("afternoon", default);
        var secondRun = await PostgresFixture.NewContext(cs).FetchRuns.AsNoTracking().OrderByDescending(r => r.Id).FirstAsync();
        var after = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().ToDictionaryAsync(j => j.ExternalId);

        Assert.Equal(1, second.JobsNew);
        Assert.Equal(3, after.Count);
        Assert.Equal(jobs["old"].FirstSeenAt, after["old"].FirstSeenAt); // unchanged by the later fetch
        Assert.True(after["nodate"].FirstSeenAt >= secondRun.StartedAt);
        // What the prepare worker sees as recent: the fresh job and the undated one, never the old board.
        var recent = after.Values.Where(j => j.FirstSeenAt > DateTimeOffset.UtcNow.AddHours(-48)).Select(j => j.ExternalId).Order();
        Assert.Equal(["fresh", "nodate"], recent);
    }

    [Fact]
    public async Task A_second_fetch_does_not_turn_a_back_catalogue_into_new_jobs()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "big", fetchedBefore: false);
        var board = Enumerable.Range(1, 50).Select(i => Job($"j{i}", posted: DateTimeOffset.UtcNow.AddDays(-30 - i))).Append(Job("today")).ToArray();
        var source = new FakeSource().Returns("big", board);

        await Processor(db, source).RunSlotAsync("morning", default);
        var started = DateTimeOffset.UtcNow.AddSeconds(-1);
        await Processor(db, source).RunSlotAsync("afternoon", default);

        var read = PostgresFixture.NewContext(cs);
        Assert.Equal(51, await read.Jobs.CountAsync());
        Assert.Equal(["today"], await read.Jobs.Where(j => j.FirstSeenAt > DateTimeOffset.UtcNow.AddHours(-48)).Select(j => j.ExternalId).ToListAsync());
        Assert.True(started < DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task A_posted_time_in_the_future_counts_as_new()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        var source = new FakeSource().Returns("acme", Job("1", posted: DateTimeOffset.UtcNow.AddDays(3)));

        await Processor(db, source).RunSlotAsync("morning", default);

        var job = await PostgresFixture.NewContext(cs).Jobs.AsNoTracking().SingleAsync();
        Assert.True(job.FirstSeenAt <= DateTimeOffset.UtcNow);
        Assert.True(job.FirstSeenAt > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Old_jobs_still_get_their_role_matches()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        var source = new FakeSource().Returns("acme", Job("old", "Senior Backend Engineer", posted: DateTimeOffset.UtcNow.AddDays(-20)));

        await Processor(db, source).RunSlotAsync("morning", default);

        var read = PostgresFixture.NewContext(cs);
        Assert.Contains(await read.Roles.Where(r => read.JobRoleMatches.Any(m => m.RoleId == r.Id)).Select(r => r.Slug).ToListAsync(), s => s == "backend-engineer");
    }

    [Fact]
    public async Task A_run_that_is_stopped_leaves_no_job_without_its_role_matches()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        foreach (var slug in new[] { "a", "b" }) await AddCompanyAsync(db, slug);
        // Company "a" is stored, then the run is stopped while "b" is still being fetched.
        using var stop = new CancellationTokenSource();
        var source = new FakeSource { WaitForCancelExcept = "a" }.Returns("a", Job("1"), Job("2"));
        var run = Processor(db, source).RunSlotAsync("morning", stop.Token);
        for (var i = 0; i < 100 && !await PostgresFixture.NewContext(cs).Companies.AnyAsync(c => c.Name == "a" && c.LastFetchStatus == "ok"); i++)
            await Task.Delay(50);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        var read = PostgresFixture.NewContext(cs);
        Assert.Equal(2, await read.Jobs.CountAsync());
        Assert.Equal(2, await read.JobRoleMatches.CountAsync(m => m.RoleId == 1));
    }

    [Fact]
    public async Task A_new_title_gets_new_role_matches()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        await Processor(db, new FakeSource().Returns("acme", Job("1", "Backend Engineer"), Job("2", "Backend Engineer"))).RunSlotAsync("morning", default);

        await Processor(db, new FakeSource().Returns("acme", Job("1", "Frontend Engineer"), Job("2", "Backend Engineer"))).RunSlotAsync("afternoon", default);

        var read = PostgresFixture.NewContext(cs);
        var matches = await (from m in read.JobRoleMatches join j in read.Jobs on m.JobId equals j.Id
                             orderby j.ExternalId select new { j.ExternalId, m.RoleId }).ToListAsync();
        Assert.Equal([("1", 2), ("2", 1)], matches.Select(m => (m.ExternalId, m.RoleId)));
    }

    [Fact]
    public async Task Stores_where_a_remote_job_is_open_to_and_updates_it()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        FetchedJob Remote(string id, string location) => Job(id) with { Location = location, WorkMode = "remote" };

        await Processor(db, new FakeSource().Returns("acme", Remote("1", "Remote - US"), Remote("2", "Remote"), Job("3"))).RunSlotAsync("morning", default);

        async Task<Dictionary<string, string>> StoredAsync() => await PostgresFixture.NewContext(cs).Jobs
            .ToDictionaryAsync(j => j.ExternalId, j => string.Join(',', j.RemoteCountries));
        Assert.Equal(new() { ["1"] = "US", ["2"] = "", ["3"] = "" }, await StoredAsync());

        await Processor(db, new FakeSource().Returns("acme", Remote("1", "Remote - US or India"), Remote("2", "Remote"), Job("3"))).RunSlotAsync("afternoon", default);
        Assert.Equal("IN,US", (await StoredAsync())["1"]);
    }

    [Theory]
    [InlineData("Software Engineer II", "software-engineer")]
    [InlineData("SDE-2", "software-engineer")]
    [InlineData("Member of Technical Staff", "software-engineer")]
    [InlineData("Senior Java Engineer", "backend-engineer")]
    [InlineData("AI Engineer", "data-scientist")]
    public async Task Common_engineering_titles_match_a_role(string title, string role)
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");

        await Processor(db, new FakeSource().Returns("acme", Job("1", title))).RunSlotAsync("morning", default);

        var read = PostgresFixture.NewContext(cs);
        Assert.Contains(role, await read.Roles.Where(r => read.JobRoleMatches.Any(m => m.RoleId == r.Id)).Select(r => r.Slug).ToListAsync());
    }

    [Fact]
    public async Task Stopping_the_run_stops_the_requests_that_are_still_going_and_frees_the_lock()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        foreach (var slug in new[] { "a", "b", "c" }) await AddCompanyAsync(db, slug);
        using var stop = new CancellationTokenSource();
        var source = new FakeSource { WaitForCancelExcept = "a", OnReturn = _ => stop.Cancel() }.Returns("a", Job("1"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Processor(db, source).RunSlotAsync("morning", stop.Token));

        Assert.Equal(2, source.Cancelled); // b and c were cut short
        Assert.Equal("running", (await PostgresFixture.NewContext(cs).FetchRuns.SingleAsync()).Status); // left for recovery
        await using var db2 = PostgresFixture.NewContext(cs);
        Assert.True((await Processor(db2, new FakeSource()).RunSlotAsync("afternoon", default)).Ran); // the lock was released
    }

    [Fact]
    public async Task Role_matches_are_stored_for_new_jobs_only()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        var source = new FakeSource().Returns("acme", Job("1", "Senior Backend Engineer"), Job("2", "Office Manager"), Job("3", "Full Stack Developer"));

        await Processor(db, source).RunSlotAsync("morning", default);

        var read = PostgresFixture.NewContext(cs);
        var matches = await (from m in read.JobRoleMatches
                             join j in read.Jobs on m.JobId equals j.Id
                             join r in read.Roles on m.RoleId equals r.Id
                             select new { j.ExternalId, r.Slug }).ToListAsync();
        Assert.Contains(matches, m => m is { ExternalId: "1", Slug: "backend-engineer" });
        Assert.Contains(matches, m => m is { ExternalId: "3", Slug: "full-stack-engineer" });
        Assert.DoesNotContain(matches, m => m.ExternalId == "2");

        // A second run sees the same jobs, adds nothing new, and does not duplicate matches.
        var before = matches.Count;
        await Processor(db, source).RunSlotAsync("morning", default);
        Assert.Equal(before, await PostgresFixture.NewContext(cs).JobRoleMatches.CountAsync());
    }

    [Fact]
    public async Task The_slot_is_planned_for_eligible_users_only()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        var ok = await AddUserAsync(db);
        var failedRow = await AddUserAsync(db, status: "failed");
        var wrongSlot = await AddUserAsync(db, slot: "evening");
        var disabled = await AddUserAsync(db, enabled: false);
        var inactive = await AddUserAsync(db, tweak: u => u.IsActive = false);
        var paused = await AddUserAsync(db, tweak: u => u.AlertsEnabled = false);
        var unsubscribed = await AddUserAsync(db, tweak: u => u.UnsubscribedAt = DateTimeOffset.UtcNow);
        var notOnboarded = await AddUserAsync(db, tweak: u => u.OnboardingCompleted = false);
        var processing = await AddUserAsync(db, status: "processing");

        var result = await Processor(db, new FakeSource().Returns("acme", Job("1"))).RunSlotAsync("morning", default);

        Assert.Equal(2, result.UsersPlanned);
        foreach (var r in new[] { ok.Row, failedRow.Row })
        {
            var s = await ScheduleAsync(cs, r.Id);
            Assert.Equal("pending", s.Status);
            Assert.NotNull(s.NextRunAt);
            Assert.Equal(0, s.Attempts);
        }
        foreach (var r in new[] { wrongSlot.Row, disabled.Row, inactive.Row, paused.Row, unsubscribed.Row, notOnboarded.Row })
            Assert.Equal("idle", (await ScheduleAsync(cs, r.Id)).Status);
        Assert.Equal("processing", (await ScheduleAsync(cs, processing.Row.Id)).Status);
    }

    [Fact]
    public async Task The_due_time_is_the_users_local_time_and_never_in_the_past()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");
        var late = await AddUserAsync(db, time: "00:00", tweak: u => u.Timezone = "Pacific/Auckland");   // already passed today
        var later = await AddUserAsync(db, time: "23:59", tweak: u => u.Timezone = "Pacific/Auckland");  // still ahead, probably
        var before = DateTimeOffset.UtcNow;

        await Processor(db, new FakeSource().Returns("acme", Job("1"))).RunSlotAsync("morning", default);

        var nowLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);
        var expectedLater = new DateTimeOffset(nowLocal.Date.AddHours(23).AddMinutes(59), tz.GetUtcOffset(nowLocal.Date.AddHours(23)));
        var lateRow = await ScheduleAsync(cs, late.Row.Id);
        var laterRow = await ScheduleAsync(cs, later.Row.Id);
        Assert.InRange(lateRow.NextRunAt!.Value, before.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.InRange(laterRow.NextRunAt!.Value, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.MaxValue);
        Assert.True(Math.Abs((laterRow.NextRunAt!.Value - expectedLater).TotalMinutes) < 1 || laterRow.NextRunAt <= DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task The_run_row_records_the_slot_and_times()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");

        await Processor(db, new FakeSource()).RunSlotAsync("evening", default);

        var run = await PostgresFixture.NewContext(cs).FetchRuns.AsNoTracking().SingleAsync();
        Assert.Equal("evening", run.SlotType);
        Assert.Equal("success", run.Status);
        Assert.True(run.FinishedAt >= run.StartedAt);
    }

    [Fact]
    public async Task At_most_the_configured_number_of_companies_are_fetched_at_once()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        for (var i = 0; i < 8; i++) await AddCompanyAsync(db, $"c{i}");
        var source = new FakeSource { Latency = TimeSpan.FromMilliseconds(50) };

        var result = await Processor(db, source, o => o.Concurrency = 3).RunSlotAsync("morning", default);

        Assert.Equal(8, source.Calls);
        Assert.InRange(source.MaxInFlight, 2, 3);
        Assert.Equal("success", result.Status);
    }

    [Fact]
    public async Task A_second_processor_cannot_run_while_the_first_holds_the_lock()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db1 = PostgresFixture.NewContext(cs);
        await using var db2 = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db1, "acme");
        var slow = new FakeSource { Gate = new TaskCompletionSource() };
        var firstRun = Processor(db1, slow).RunSlotAsync("morning", default);
        await slow.Entered.Task;

        var blocked = await Processor(db2, new FakeSource()).RunSlotAsync("morning", default);

        Assert.False(blocked.Ran);
        slow.Gate.SetResult();
        Assert.True((await firstRun).Ran);
        Assert.Equal(1, await PostgresFixture.NewContext(cs).FetchRuns.CountAsync());

        // The lock was released, so a later run works.
        Assert.True((await Processor(db2, new FakeSource()).RunSlotAsync("morning", default)).Ran);
    }

    [Fact]
    public async Task The_timer_entry_point_runs_a_due_slot_once()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        var source = new FakeSource().Returns("acme", Job("1"));
        void AlwaysDue(FetchOptions o) { o.SlotTimes = ["00:00", "00:00", "00:00"]; o.MaxLatenessHours = 24; }

        var first = await Processor(db, source, AlwaysDue).RunDueSlotAsync(default);
        var second = await Processor(db, source, AlwaysDue).RunDueSlotAsync(default);
        var third = await Processor(db, source, AlwaysDue).RunDueSlotAsync(default);

        Assert.Equal("morning", first.Slot);
        Assert.Equal("afternoon", second.Slot);
        Assert.Equal("evening", third.Slot);
        Assert.False((await Processor(db, source, AlwaysDue).RunDueSlotAsync(default)).Ran);
        Assert.Equal(3, await PostgresFixture.NewContext(cs).FetchRuns.CountAsync());
    }

    [Fact]
    public async Task Nothing_runs_when_no_slot_is_due()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var source = new FakeSource();
        // A window of zero hours that started 12 hours from now never covers the current time of day.
        var hour = (DateTime.UtcNow.AddHours(12)).ToString("HH") + ":00";

        var result = await Processor(db, source, o => { o.TimeZone = "UTC"; o.SlotTimes = [hour, hour, hour]; o.MaxLatenessHours = 0; })
            .RunDueSlotAsync(default);

        Assert.False(result.Ran);
        Assert.Equal(0, await PostgresFixture.NewContext(cs).FetchRuns.CountAsync());
    }

    [Fact]
    public async Task A_crashed_run_is_failed_by_the_next_run_and_does_not_block_its_slot()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        db.FetchRuns.Add(new FetchRun { SlotType = "morning", Status = "running", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-90) });
        await db.SaveChangesAsync();
        void AlwaysDue(FetchOptions o) { o.SlotTimes = ["00:00", "00:00", "00:00"]; o.MaxLatenessHours = 24; }

        var result = await Processor(db, new FakeSource(), AlwaysDue).RunDueSlotAsync(default);

        Assert.Equal("morning", result.Slot);
        var runs = await PostgresFixture.NewContext(cs).FetchRuns.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
        Assert.Equal(["failed", "success"], runs.Select(r => r.Status));
        Assert.Contains("Orphaned", runs[0].ErrorSummary);
    }

    [Fact]
    public async Task A_database_error_for_one_company_is_recorded_and_the_others_still_run()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "broken");
        await AddCompanyAsync(db, "fine");
        // A title over 500 characters is cut by the client; here the source skips that and sends a bad work mode instead.
        var bad = new FetchedJob("1", "T", null, null, "https://e.com/1", null, DateTimeOffset.UtcNow, "sideways");
        var source = new FakeSource().Returns("broken", bad).Returns("fine", Job("2"));

        var result = await Processor(db, source).RunSlotAsync("morning", default);

        Assert.Equal("partial", result.Status);
        var companies = await PostgresFixture.NewContext(cs).Companies.AsNoTracking().ToDictionaryAsync(c => c.AtsSlug);
        Assert.Equal("failed", companies["broken"].LastFetchStatus);
        Assert.Equal("ok", companies["fine"].LastFetchStatus);
        Assert.Equal(["2"], await PostgresFixture.NewContext(cs).Jobs.Select(j => j.ExternalId).ToListAsync());
    }

    private sealed class ListedOnly(params string[] ids) : IJobSource
    {
        public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken) =>
            Task.FromResult(JobSourceResult.Success([]) with { StillOpen = ids });
    }

    [Fact]
    public async Task Jobs_that_are_only_listed_stay_open_and_the_others_are_closed()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        await Processor(db, new FakeSource().Returns("acme", Job("1"), Job("2"), Job("3"))).RunSlotAsync("morning", default);
        await db.Jobs.Where(j => j.ExternalId == "3").ExecuteUpdateAsync(set => set.SetProperty(j => j.IsActive, false));

        await new FetchProcessor(db, new ListedOnly("1", "3"), Options.Create(new FetchOptions { DelayMs = 0 }), NullLogger<FetchProcessor>.Instance)
            .RunSlotAsync("afternoon", default);

        Assert.Equal([("1", true), ("2", false), ("3", true)],
            (await db.Jobs.AsNoTracking().OrderBy(j => j.ExternalId).ToListAsync()).Select(j => (j.ExternalId, j.IsActive)));
    }

    private sealed class PartOfTheList : IJobSource
    {
        public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken) =>
            Task.FromResult(JobSourceResult.Success([]) with { StillOpen = ["1"], IsWholeList = false });
    }

    [Fact]
    public async Task A_list_that_was_not_read_to_the_end_closes_only_jobs_not_seen_for_two_weeks()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        await AddCompanyAsync(db, "acme");
        await Processor(db, new FakeSource().Returns("acme", Job("1"), Job("2"), Job("3"))).RunSlotAsync("morning", default);
        await db.Jobs.Where(j => j.ExternalId == "3").ExecuteUpdateAsync(set => set.SetProperty(j => j.LastSeenAt, DateTimeOffset.UtcNow.AddDays(-15)));

        await new FetchProcessor(db, new PartOfTheList(), Options.Create(new FetchOptions { DelayMs = 0 }), NullLogger<FetchProcessor>.Instance)
            .RunSlotAsync("afternoon", default);

        Assert.Equal([("1", true), ("2", true), ("3", false)],
            (await db.Jobs.AsNoTracking().OrderBy(j => j.ExternalId).ToListAsync()).Select(j => (j.ExternalId, j.IsActive)));
    }

    [Fact]
    public async Task Titles_and_stored_jobs_are_read_from_the_database_for_the_boards()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using var db = PostgresFixture.NewContext(cs);
        var company = await AddCompanyAsync(db, "acme");
        await Processor(db, new FakeSource().Returns("acme", Job("1"))).RunSlotAsync("morning", default);
        await using var services = new ServiceCollection().AddScoped(_ => PostgresFixture.NewContext(cs)).BuildServiceProvider();
        var jobs = new JobAlert.Infrastructure.Jobs.Boards.BoardJobs(services.GetRequiredService<IServiceScopeFactory>());

        Assert.Equal("Backend Engineer", (await jobs.StoredTitlesAsync(company.Id, default))["1"]);
        Assert.Empty(await jobs.StoredTitlesAsync(company.Id + 1, default));
        Assert.Equal(["Data Engineer"], await jobs.TitlesWithRoleAsync(["Cook", "Data Engineer"], default));
    }
}
