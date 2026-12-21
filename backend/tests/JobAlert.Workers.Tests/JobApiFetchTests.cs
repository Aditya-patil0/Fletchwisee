using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs.Search;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Infrastructure.Security;
using JobAlert.Workers.Fetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>The job search APIs inside a fetch run, on a real database, with the APIs replaced.</summary>
[Collection(PostgresCollection.Name)]
public class JobApiFetchTests(PostgresFixture pg) : IAsyncLifetime
{
    private static readonly ApiKeyProtector Protector = new(
        new ConfigurationBuilder().AddInMemoryCollection([new("Encryption:Key", Convert.ToBase64String(new byte[32]))]).Build(),
        NullLogger<ApiKeyProtector>.Instance);

    private string _cs = string.Empty;
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _cs = await pg.CreateDatabaseAsync();
        _db = PostgresFixture.NewContext(_cs);
    }

    public Task DisposeAsync() => _db.DisposeAsync().AsTask();

    private sealed class FakeApi(string code, bool byCountry = false, bool needsAppId = false) : IJobSearchApi
    {
        public string Code => code;
        public bool SearchesByCountry => byCountry;
        public bool NeedsAppId => needsAppId;
        public List<JobSearch> Searches { get; } = [];
        public JobApiKeys? Keys { get; private set; }
        public Func<JobSearch, JobSearchResult> Answer { get; set; } = _ => new JobSearchResult([]);

        public Task<JobSearchResult> SearchAsync(JobSearch search, JobApiKeys keys, CancellationToken cancellationToken)
        {
            Searches.Add(search);
            Keys = keys;
            return Task.FromResult(Answer(search));
        }
    }

    private sealed class Boards : IJobSource
    {
        public Dictionary<string, JobSourceResult> Results { get; } = [];
        public int Calls { get; private set; }

        public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Results.GetValueOrDefault(company.AtsSlug, JobSourceResult.Success([])));
        }
    }

    private static FoundJob Found(
        string title, string company = "Acme", string location = "Pune, India", string? text = "text", double daysAgo = 0.1, bool remote = false) =>
        FoundJobs.Create(company, title, location, $"https://example.com/{Uri.EscapeDataString(title)}", text,
            DateTimeOffset.UtcNow.AddDays(-daysAgo), remote, ["IN"])!;

    private static JobSearchResult Jobs(params FoundJob[] jobs) => new(jobs);

    private async Task<FetchRunResult> RunAsync(Boards? boards, params IJobSearchApi[] apis)
    {
        await using var db = PostgresFixture.NewContext(_cs);
        var fetch = new JobApiFetch(db, apis, Protector, Options.Create(new JobApiOptions { DelayMs = 0 }), NullLogger<JobApiFetch>.Instance);
        return await new FetchProcessor(
            db, boards ?? new Boards(), Options.Create(new FetchOptions { DelayMs = 0 }), NullLogger<FetchProcessor>.Instance, apis: fetch)
            .RunSlotAsync("morning", default);
    }

    /// <summary>Enters a key, as an admin would, and sets the searches per run.</summary>
    private async Task SetUpAsync(string code, int calls, bool appId = false)
    {
        var row = await _db.JobApis.SingleAsync(a => a.Code == code);
        Protector.SetApiKey(row, "the-key");
        if (appId) Protector.SetAppId(row, "the-id");
        row.CallsPerRun = calls;
        await _db.SaveChangesAsync();
    }

    private async Task SearchForAsync(string[] terms, string[] places) =>
        await _db.JobSearchSettings.ExecuteUpdateAsync(set => set
            .SetProperty(s => s.SearchTerms, terms).SetProperty(s => s.Countries, places).SetProperty(s => s.Locations, places));

    private Task<JobApi> ApiAsync(string code) => PostgresFixture.NewContext(_cs).JobApis.SingleAsync(a => a.Code == code);

    private Task<List<Job>> StoredAsync() => PostgresFixture.NewContext(_cs).Jobs.OrderBy(j => j.Title).ToListAsync();

    private async Task<Company> AddCompanyAsync(string name, bool active = true)
    {
        var company = new Company
        {
            Name = name, AtsSlug = name.ToLowerInvariant().Replace(' ', '-'), CompanyTypeId = 2, IsActive = active,
            LastFetchedAt = DateTimeOffset.UtcNow.AddDays(-1), CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        _db.Companies.Add(company);
        await _db.SaveChangesAsync();
        return company;
    }

    [Fact]
    public async Task The_migration_fills_in_the_defaults_and_adds_the_two_roles()
    {
        var (saved, defaults) = (await _db.JobSearchSettings.SingleAsync(), JobSearchSettings.Defaults);
        Assert.Equal(defaults.SearchTerms, saved.SearchTerms);
        Assert.Equal(defaults.Countries, saved.Countries);
        Assert.Equal(defaults.Locations, saved.Locations);
        Assert.Equal((defaults.MaxAgeDays, defaults.ResultsPerPage, defaults.KeepDays), (saved.MaxAgeDays, saved.ResultsPerPage, saved.KeepDays));

        var apis = await _db.JobApis.ToDictionaryAsync(a => a.Code);
        Assert.Equal(["adzuna", "ashby", "bright_data", "google_jobs", "greenhouse", "jsearch", "lever", "smartrecruiters", "workday"], apis.Keys.Order());
        Assert.All(apis.Values, a => Assert.True(a is { IsEnabled: true, ApiKeyEncrypted: null }));
        Assert.Equal((25, 2, 1, 55), (apis["adzuna"].CallsPerRun, apis["google_jobs"].CallsPerRun, apis["jsearch"].CallsPerRun, apis["bright_data"].CallsPerRun));
        Assert.Equal((2500, 250, 100, 5000), (apis["adzuna"].MonthlyLimit, apis["google_jobs"].MonthlyLimit, apis["jsearch"].MonthlyLimit, apis["bright_data"].MonthlyLimit));
        Assert.All(JobApi.Defaults, d => Assert.Equal((d.Value.CallsPerRun, (int?)d.Value.MonthlyLimit), (apis[d.Key].CallsPerRun, apis[d.Key].MonthlyLimit)));
        Assert.All(JobApi.Boards, code => Assert.Equal((0, (int?)null), (apis[code].CallsPerRun, apis[code].MonthlyLimit)));

        var names = await _db.Roles.Select(r => r.Name).ToListAsync();
        Assert.Contains("AI Engineer", names);
        Assert.Contains("Data / Business Analyst", names);

        // Every search word finds jobs of at least one role, otherwise its searches would be wasted.
        var wanted = await Infrastructure.Jobs.JobRoleMatcher.TitlesWithRoleAsync(_db, saved.SearchTerms, default);
        Assert.Equal(saved.SearchTerms.Order(), wanted.Order());
    }

    [Fact]
    public async Task Without_a_key_nothing_is_asked_and_the_run_is_as_before()
    {
        await AddCompanyAsync("Board Co");
        var api = new FakeApi(JobApi.Adzuna, byCountry: true, needsAppId: true);

        var result = await RunAsync(null, api);

        Assert.Equal(("success", 1), (result.Status, result.Companies));
        Assert.Empty(api.Searches);
        Assert.Null((await ApiAsync(JobApi.Adzuna)).LastRunAt);
    }

    [Fact]
    public async Task Keeps_the_jobs_that_match_a_role_with_their_new_company()
    {
        await SetUpAsync(JobApi.GoogleJobs, 1);
        var api = new FakeApi(JobApi.GoogleJobs)
        {
            Answer = _ => Jobs(Found("Senior Data Analyst (Excel)"), Found("AI/ML Engineer", "Beta Labs Pvt. Ltd.", remote: true), Found("Truck Driver", "Gamma")),
        };

        var result = await RunAsync(null, api);

        Assert.Equal(("success", 3, 2), (result.Status, result.JobsSeen, result.JobsNew));
        Assert.Equal("the-key", api.Keys!.ApiKey);
        var jobs = await StoredAsync();
        Assert.Equal(["AI/ML Engineer", "Senior Data Analyst (Excel)"], jobs.Select(j => j.Title));
        Assert.All(jobs, j => Assert.Equal((JobApi.GoogleJobs, true), (j.Source, j.IsActive)));
        Assert.Equal(["IN"], jobs[0].RemoteCountries);
        Assert.Equal(2, await _db.JobRoleMatches.Select(m => m.JobId).Distinct().CountAsync());
        var companies = await _db.Companies.OrderBy(c => c.Name).ToListAsync();
        Assert.Equal(["Acme", "Beta Labs Pvt. Ltd."], companies.Select(c => c.Name)); // none for the truck driver
        Assert.All(companies, c => Assert.Equal((Company.FromApi, CompanyType.OtherId), (c.AtsType, c.CompanyTypeId)));
        var row = await ApiAsync(JobApi.GoogleJobs);
        Assert.Equal(("ok", 1, 3, 2, (string?)null), (row.LastStatus, row.LastCalls, row.LastJobs, row.LastNewJobs, row.LastError));
    }

    [Fact]
    public async Task One_job_from_two_apis_is_stored_once_with_the_longer_text()
    {
        await SetUpAsync(JobApi.GoogleJobs, 1);
        await SetUpAsync(JobApi.JSearch, 1);
        var jsearch = new FakeApi(JobApi.JSearch) { Answer = _ => Jobs(Found("Data Analyst", "Acme Inc", "Bangalore", "the whole long text")) };
        var google = new FakeApi(JobApi.GoogleJobs) { Answer = _ => Jobs(Found("Data Analyst", "ACME", "Bengaluru, India", "short"), Found("Data analyst", "Acme", "Bengaluru")) };

        var result = await RunAsync(null, google, jsearch);

        Assert.Equal(1, result.JobsNew);
        var job = Assert.Single(await StoredAsync());
        Assert.Equal((JobApi.GoogleJobs, "the whole long text"), (job.Source, job.DescriptionText)); // Google Jobs is asked last
        Assert.Equal(1, await _db.Companies.CountAsync());
        Assert.Equal(0, (await RunAsync(null, google, jsearch)).JobsNew);
    }

    [Fact]
    public async Task A_company_with_a_board_keeps_only_its_board_and_one_switched_off_stays_off()
    {
        await SetUpAsync(JobApi.JSearch, 1);
        await AddCompanyAsync("Stripe");
        await AddCompanyAsync("Bad Agency", active: false);
        var api = new FakeApi(JobApi.JSearch) { Answer = _ => Jobs(Found("Data Analyst", "Stripe, Inc."), Found("Data Analyst", "Bad Agency")) };

        Assert.Equal(0, (await RunAsync(null, api)).JobsNew);

        // With Greenhouse off nobody reads the board, so the API's jobs of that company are welcome.
        await _db.JobApis.Where(a => a.Code == JobApi.Greenhouse).ExecuteUpdateAsync(set => set.SetProperty(a => a.IsEnabled, false));
        var boards = new Boards();
        var result = await RunAsync(boards, api);
        Assert.Equal((0, 0, 1, "success"), (boards.Calls, result.Companies, result.JobsNew, result.Status));
        Assert.Equal("Stripe", await _db.Companies.Where(c => c.Id == _db.Jobs.Single().CompanyId).Select(c => c.Name).SingleAsync());
    }

    [Fact]
    public async Task A_renamed_company_is_still_found()
    {
        await SetUpAsync(JobApi.JSearch, 1);
        var api = new FakeApi(JobApi.JSearch) { Answer = _ => Jobs(Found("Data Analyst", "acme global")) };
        await RunAsync(null, api);
        await _db.Companies.ExecuteUpdateAsync(set => set.SetProperty(c => c.Name, "The Acme Group").SetProperty(c => c.CompanyTypeId, (short)3));

        Assert.Equal("success", (await RunAsync(null, api)).Status);
        Assert.Equal("The Acme Group", (await _db.Companies.AsNoTracking().SingleAsync()).Name);
    }

    [Fact]
    public async Task Jobs_without_a_company_and_companies_with_very_long_names_are_stored()
    {
        await SetUpAsync(JobApi.JSearch, 1);
        var longName = string.Join(' ', Enumerable.Repeat("Very Long Company", 20));
        var api = new FakeApi(JobApi.JSearch)
        {
            Answer = _ => Jobs(Found("Data Analyst", ""), Found("Data Analyst", "???"), Found("Data Analyst", longName), Found("Data Analyst", longName + " B")),
        };

        Assert.Equal("success", (await RunAsync(null, api)).Status);
        Assert.Equal("success", (await RunAsync(null, api)).Status);
        var names = await _db.Companies.Select(c => c.Name).ToListAsync();
        Assert.Contains("Company not given", names);
        Assert.Equal(2, names.Count); // the long names are the same after they are cut to 200 characters
    }

    [Fact]
    public async Task Each_run_goes_on_with_the_next_searches_and_then_starts_again()
    {
        await SetUpAsync(JobApi.Adzuna, 3, appId: true);
        await SearchForAsync(["data analyst", "ai engineer"], ["in", "us"]);
        var api = new FakeApi(JobApi.Adzuna, byCountry: true, needsAppId: true);

        await RunAsync(null, api);
        await RunAsync(null, api);

        Assert.Equal(
            ["data analyst in", "data analyst us", "ai engineer in", "ai engineer us", "data analyst in", "data analyst us"],
            api.Searches.Select(s => $"{s.Term} {s.Place}"));
        Assert.Equal("the-id", api.Keys!.AppId);

        // Never the same search twice in one run.
        await SetUpAsync(JobApi.Adzuna, 40, appId: true);
        api.Searches.Clear();
        await RunAsync(null, api);
        Assert.Equal(4, api.Searches.Count);
    }

    [Fact]
    public async Task A_refused_key_stops_the_api_keeps_its_place_and_does_not_stop_the_run()
    {
        await AddCompanyAsync("Board Co");
        await SetUpAsync(JobApi.GoogleJobs, 5);
        var api = new FakeApi(JobApi.GoogleJobs) { Answer = _ => JobSearchResult.Fail(JobSourceFailure.KeyRefused, "check the key") };

        var result = await RunAsync(null, api);
        await RunAsync(null, api);

        Assert.Equal("partial", result.Status);
        Assert.Equal(2, api.Searches.Count); // one per run
        Assert.Equal(api.Searches[0], api.Searches[1] with { MaxCalls = api.Searches[0].MaxCalls });
        var row = await ApiAsync(JobApi.GoogleJobs);
        Assert.Equal(("failed", "check the key", (short)2, 0), (row.LastStatus, row.LastError, row.ConsecutiveFailures, row.NextPosition));
        Assert.Contains("Google Jobs: check the key", (await PostgresFixture.NewContext(_cs).FetchRuns.OrderBy(r => r.Id).LastAsync()).ErrorSummary);

        api.Answer = _ => Jobs();
        await RunAsync(null, api);
        Assert.Equal((short)0, (await ApiAsync(JobApi.GoogleJobs)).ConsecutiveFailures);
    }

    [Fact]
    public async Task Some_failed_searches_are_reported_and_three_in_a_row_stop_the_api()
    {
        await SetUpAsync(JobApi.JSearch, 8);
        await SearchForAsync(Enumerable.Range(1, 8).Select(i => $"word {i}").ToArray(), ["India"]);
        var api = new FakeApi(JobApi.JSearch)
        {
            Answer = s => s.Term is "word 1" or "word 3" ? Jobs() : JobSearchResult.Fail(JobSourceFailure.Timeout, "no answer"),
        };

        var result = await RunAsync(null, api);

        Assert.Equal(6, api.Searches.Count); // 1 works, 2 fails, 3 works, 4 to 6 fail
        Assert.Equal("partial", result.Status);
        var row = await ApiAsync(JobApi.JSearch);
        Assert.Equal(("ok", "4 of 6 searches failed. no answer", 3), (row.LastStatus, row.LastError, row.NextPosition));
    }

    [Fact]
    public async Task The_run_fails_only_when_every_board_and_every_api_failed()
    {
        await AddCompanyAsync("Broken");
        await SetUpAsync(JobApi.JSearch, 1);
        var boards = new Boards();
        boards.Results["broken"] = JobSourceResult.Fail(JobSourceFailure.ServerError, "boom");
        var api = new FakeApi(JobApi.JSearch);

        Assert.Equal("partial", (await RunAsync(boards, api)).Status);
        api.Answer = _ => JobSearchResult.Fail(JobSourceFailure.Timeout, "no answer");
        Assert.Equal("failed", (await RunAsync(boards, api)).Status);
    }

    [Fact]
    public async Task A_job_not_found_again_is_closed_after_the_days_to_keep_it_and_board_jobs_are_left_alone()
    {
        await SetUpAsync(JobApi.JSearch, 1);
        var board = await AddCompanyAsync("Broken");
        var boards = new Boards();
        boards.Results["broken"] = JobSourceResult.Success([new FetchedJob("1", "Backend Engineer", "Pune", null, "https://e.com/1", null, DateTimeOffset.UtcNow, "onsite")]);
        var api = new FakeApi(JobApi.JSearch) { Answer = _ => Jobs(Found("Data Analyst"), Found("AI Engineer")) };
        await RunAsync(boards, api);
        await _db.Jobs.ExecuteUpdateAsync(set => set.SetProperty(j => j.LastSeenAt, DateTimeOffset.UtcNow.AddDays(-15)));

        // The board is down and one of the two jobs is found again.
        boards.Results["broken"] = JobSourceResult.Fail(JobSourceFailure.ServerError, "boom");
        api.Answer = _ => Jobs(Found("Data Analyst"));
        await RunAsync(boards, api);

        Assert.Equal([("AI Engineer", false), ("Backend Engineer", true), ("Data Analyst", true)], (await StoredAsync()).Select(j => (j.Title, j.IsActive)));
        Assert.Equal(board.Id, (await StoredAsync())[1].CompanyId);
    }

    [Fact]
    public async Task A_job_posted_within_the_searched_days_is_new_and_an_older_one_is_not()
    {
        await SetUpAsync(JobApi.JSearch, 1);
        var api = new FakeApi(JobApi.JSearch) { Answer = _ => Jobs(Found("Data Analyst", daysAgo: 2.5), Found("AI Engineer", daysAgo: 10)) };
        await RunAsync(null, api);

        var jobs = await StoredAsync();
        Assert.InRange(jobs[0].FirstSeenAt, DateTimeOffset.UtcNow.AddDays(-10.1), DateTimeOffset.UtcNow.AddDays(-9.9));
        Assert.InRange(jobs[1].FirstSeenAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
    }

    [Fact]
    public async Task A_key_saved_with_another_encryption_key_is_a_failure_that_says_what_to_do()
    {
        await SetUpAsync(JobApi.JSearch, 1);
        await _db.JobApis.Where(a => a.Code == JobApi.JSearch).ExecuteUpdateAsync(set => set.SetProperty(a => a.ApiKeyEncrypted, "v1:AAAA"));
        var api = new FakeApi(JobApi.JSearch);

        await RunAsync(null, api);

        Assert.Empty(api.Searches);
        Assert.Contains("Enter it again", (await ApiAsync(JobApi.JSearch)).LastError);
    }

    private Task<int> CallsAsync(string code) =>
        PostgresFixture.NewContext(_cs).JobApiCalls.Where(c => c.Code == code && c.Month == JobApiBudget.ThisMonth).Select(c => c.Calls).SingleOrDefaultAsync();

    private Task LimitAsync(string code, int? limit) =>
        _db.JobApis.Where(a => a.Code == code).ExecuteUpdateAsync(set => set.SetProperty(a => a.MonthlyLimit, limit));

    [Fact]
    public async Task An_api_stops_at_its_monthly_limit_and_goes_on_when_there_is_room_again()
    {
        await SetUpAsync(JobApi.Adzuna, 3, appId: true);
        await SearchForAsync(["data analyst", "ai engineer"], ["in", "us"]);
        await LimitAsync(JobApi.Adzuna, 4);
        _db.JobApiCalls.Add(new JobApiCalls { Code = JobApi.Adzuna, Month = JobApiBudget.ThisMonth.AddMonths(-1), Calls = 999 });
        await _db.SaveChangesAsync();
        var api = new FakeApi(JobApi.Adzuna, byCountry: true, needsAppId: true);

        await RunAsync(null, api);
        Assert.Equal(("ok", 3), ((await ApiAsync(JobApi.Adzuna)).LastStatus, await CallsAsync(JobApi.Adzuna)));

        var result = await RunAsync(null, api);
        var row = await ApiAsync(JobApi.Adzuna);
        Assert.Equal(("limit", "Monthly limit reached", 1), (row.LastStatus, row.LastError, row.LastCalls));
        Assert.Equal(("success", 4, 4), (result.Status, api.Searches.Count, await CallsAsync(JobApi.Adzuna)));

        await RunAsync(null, api);
        row = await ApiAsync(JobApi.Adzuna);
        Assert.Equal(("limit", "Monthly limit reached", (short)0), (row.LastStatus, row.LastError, row.ConsecutiveFailures));
        Assert.Equal(4, api.Searches.Count);

        await LimitAsync(JobApi.Adzuna, null);
        await RunAsync(null, api);
        Assert.Equal(("ok", 7), ((await ApiAsync(JobApi.Adzuna)).LastStatus, await CallsAsync(JobApi.Adzuna)));
    }

    [Fact]
    public async Task Tries_again_count_as_calls_too()
    {
        await SetUpAsync(JobApi.JSearch, 5);
        await LimitAsync(JobApi.JSearch, 4);
        var api = new FakeApi(JobApi.JSearch) { Answer = _ => new JobSearchResult([]) with { Calls = 2 } };

        await RunAsync(null, api);

        Assert.Equal((2, 4), (api.Searches.Count, await CallsAsync(JobApi.JSearch)));
    }

    [Fact]
    public async Task Many_at_the_same_moment_never_pass_the_limit()
    {
        await LimitAsync(JobApi.JSearch, 5);
        var taken = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            await using var db = PostgresFixture.NewContext(_cs);
            return await new JobApiBudget(db).TakeAsync(JobApi.JSearch, default);
        }));
        Assert.Equal(5, taken.Count(t => t is not null));
        Assert.Equal(5, await CallsAsync(JobApi.JSearch));
    }

    private static FoundJob Linked(FoundJob job, params string[] links) => job with { ApplyLinks = links };

    private Task<List<Company>> CompaniesAsync() => PostgresFixture.NewContext(_cs).Companies.OrderBy(c => c.Name).ToListAsync();

    [Fact]
    public async Task Links_to_apply_give_companies_their_board()
    {
        await SetUpAsync(JobApi.GoogleJobs, 1);
        await AddCompanyAsync("Working Board");
        var switchedOff = await AddCompanyAsync("Bad Agency", active: false);
        await _db.Companies.Where(c => c.Id == switchedOff.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.AtsType, Company.FromApi));
        var api = new FakeApi(JobApi.GoogleJobs)
        {
            Answer = _ => Jobs(
                Linked(Found("Data Analyst", "Acme Pvt Ltd"), "https://www.linkedin.com/1", "https://acme.wd3.myworkdayjobs.com/en-US/Careers/job/Pune/Data-Analyst_R1"),
                Linked(Found("Truck Driver", "Gamma"), "https://jobs.lever.co/gamma/1"),
                Linked(Found("Data Analyst", "Working Board"), "https://jobs.lever.co/working/1"),
                Linked(Found("Data Analyst", "Bad Agency"), "https://jobs.ashbyhq.com/bad/1"),
                Found("Data Analyst", "No Link")),
        };

        await RunAsync(null, api);

        var companies = (await CompaniesAsync()).ToDictionary(c => c.Name);
        var acme = companies["Acme Pvt Ltd"];
        Assert.Equal(("workday", "acme", "acme.wd3.myworkdayjobs.com", "Careers"), (acme.AtsType, acme.AtsSlug, acme.AtsHost, acme.AtsSite));
        Assert.Equal(("lever", "gamma", true), (companies["Gamma"].AtsType, companies["Gamma"].AtsSlug, companies["Gamma"].IsActive));
        Assert.Equal("greenhouse", companies["Working Board"].AtsType);
        Assert.False(companies["Bad Agency"].IsActive);
        Assert.Equal("api", companies["No Link"].AtsType);
        Assert.Equal(5, companies.Count);
    }

    [Fact]
    public async Task A_found_board_is_read_in_the_next_run_and_then_closes_the_jobs_of_the_api()
    {
        await SetUpAsync(JobApi.GoogleJobs, 1);
        var api = new FakeApi(JobApi.GoogleJobs) { Answer = _ => Jobs(Linked(Found("Data Analyst", "Acme"), "https://jobs.lever.co/acme/1")) };
        await RunAsync(null, api);
        await _db.Companies.ExecuteUpdateAsync(set => set.SetProperty(c => c.Name, "The Acme Group"));
        var boards = new Boards();
        boards.Results["acme"] = JobSourceResult.Success([new FetchedJob("lever-1", "Data Analyst", "Pune", null, "https://jobs.lever.co/acme/1", null, DateTimeOffset.UtcNow, "onsite")]);

        var result = await RunAsync(boards, api);

        Assert.Equal((1, "success"), (result.Companies, result.Status));
        Assert.Equal("The Acme Group", Assert.Single(await CompaniesAsync()).Name);
        Assert.Equal([(JobApi.GoogleJobs, false), (JobApi.Lever, true)], (await StoredAsync()).OrderBy(j => j.Source).Select(j => (j.Source, j.IsActive)));
    }

    [Fact]
    public async Task Each_kind_of_board_has_its_own_switch()
    {
        await AddCompanyAsync("Green");
        var lever = await AddCompanyAsync("Lev");
        await _db.Companies.Where(c => c.Id == lever.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.AtsType, JobApi.Lever));
        await SetUpAsync(JobApi.JSearch, 1);
        await _db.JobApis.Where(a => a.Code == JobApi.Lever).ExecuteUpdateAsync(set => set.SetProperty(a => a.IsEnabled, false));
        var boards = new Boards();

        var result = await RunAsync(boards, new FakeApi(JobApi.JSearch));

        Assert.Equal((1, 1), (boards.Calls, result.Companies));
    }
}
