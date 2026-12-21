using System.Net;
using System.Text;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Jobs.Boards;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

public class JobBoardTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        private int _inFlight;
        public int MaxInFlight;
        public List<(HttpMethod Method, string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            lock (Requests)
            {
                Requests.Add((request.Method, request.RequestUri!.AbsoluteUri, body));
                MaxInFlight = Math.Max(MaxInFlight, ++_inFlight);
            }
            await Task.Delay(1, ct);
            lock (Requests) _inFlight--;
            var (status, text) = answer(request, body);
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeJobs : IBoardJobs
    {
        public Dictionary<string, string> Stored { get; } = [];

        public Task<HashSet<string>> TitlesWithRoleAsync(string[] titles, CancellationToken cancellationToken) =>
            Task.FromResult(titles.Where(t => t.Contains("Engineer")).ToHashSet());

        public Task<Dictionary<string, string>> StoredTitlesAsync(int companyId, CancellationToken cancellationToken) => Task.FromResult(Stored);
    }

    private static FakeHandler Always(string body, HttpStatusCode status = HttpStatusCode.OK) => new((_, _) => (status, body));

    private static BoardHttp Http(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new GreenhouseOptions { BackoffBaseMs = 1, Retries = 2, TimeoutSec = 5 }));

    private static readonly Company Acme = new() { Id = 1, Name = "Acme", AtsSlug = "acme" };

    private static readonly Company AcmeWorkday = new()
    {
        Id = 2, Name = "Acme", AtsType = JobApi.Workday, AtsSlug = "acme", AtsHost = "acme.wd5.myworkdayjobs.com", AtsSite = "Careers",
    };

    [Fact]
    public async Task Lever_reads_every_posting()
    {
        var handler = Always("""
            [
              {"id":"ad208490-4052-4f91-a57e-433f2d1e484b","text":"Backend Engineer","country":"IN","workplaceType":"hybrid","createdAt":1788199939703,
               "categories":{"location":"Pune","allLocations":["Pune","Bengaluru"],"department":"Platform","team":"Core"},
               "descriptionPlain":"Build things.","lists":[{"text":"You have","content":"<li>C# &amp; SQL</li><li>Care</li>"}],"additionalPlain":"Apply now.",
               "hostedUrl":"https://jobs.lever.co/acme/1","applyUrl":"https://jobs.lever.co/acme/1/apply"},
              {"id":"2","text":"Data Engineer","country":"US","workplaceType":"remote","categories":{"location":"Anywhere"},"hostedUrl":"https://jobs.lever.co/acme/2"},
              {"id":"3","text":"No address","categories":{}}
            ]
            """);

        var result = await new LeverBoard(Http(handler)).GetJobsAsync(Acme, default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal("https://api.lever.co/v0/postings/acme?mode=json", handler.Requests.Single().Url);
        Assert.Equal(2, result.Jobs.Count);
        var (first, second) = (result.Jobs[0], result.Jobs[1]);
        Assert.Equal(("ad208490-4052-4f91-a57e-433f2d1e484b", "Backend Engineer", "Pune; Bengaluru", "Platform", "hybrid"),
            (first.ExternalId, first.Title, first.Location, first.Department, first.WorkMode));
        Assert.Equal("https://jobs.lever.co/acme/1/apply", first.Url);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1788199939703), first.PostedAt);
        Assert.Contains("Build things.", first.DescriptionText);
        Assert.Contains("You have", first.DescriptionText);
        Assert.Contains("C# & SQL", first.DescriptionText);
        Assert.EndsWith("Apply now.", first.DescriptionText);
        Assert.Equal(("remote", "https://jobs.lever.co/acme/2"), (second.WorkMode, second.Url));
        Assert.Equal(["US"], second.RemoteCountries!);
        Assert.Null(second.PostedAt);
    }

    [Fact]
    public async Task Ashby_reads_the_listed_jobs()
    {
        var handler = Always("""
            {"jobs":[
              {"id":"a1","title":" ML Engineer ","department":"AI","location":"Remote - India","secondaryLocations":[{"location":"Hyderabad"}],
               "publishedAt":"2026-12-20T14:29:08.532+00:00","isListed":true,"isRemote":true,"workplaceType":"Remote",
               "jobUrl":"https://jobs.ashbyhq.com/acme/a1","applyUrl":"https://jobs.ashbyhq.com/acme/a1/application","descriptionPlain":"Models"},
              {"id":"a2","title":"Office Engineer","location":"London","workplaceType":"OnSite","isListed":true,"jobUrl":"https://jobs.ashbyhq.com/acme/a2"},
              {"id":"a3","title":"Secret Engineer","location":"London","isListed":false,"jobUrl":"https://jobs.ashbyhq.com/acme/a3"}
            ]}
            """);

        var result = await new AshbyBoard(Http(handler)).GetJobsAsync(new Company { AtsSlug = "The Acme Co" }, default);

        Assert.Equal("https://api.ashbyhq.com/posting-api/job-board/The%20Acme%20Co?includeCompensation=true", handler.Requests.Single().Url);
        Assert.Equal(["a1", "a2"], result.Jobs.Select(j => j.ExternalId));
        var first = result.Jobs[0];
        Assert.Equal(("ML Engineer", "Remote - India; Hyderabad", "remote", "Models"), (first.Title, first.Location, first.WorkMode, first.DescriptionText));
        Assert.Equal("https://jobs.ashbyhq.com/acme/a1/application", first.Url);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 14, 29, 8, 532, TimeSpan.Zero), first.PostedAt);
        Assert.Equal("onsite", result.Jobs[1].WorkMode);
    }

    private static string SmartPage(int total, params (string Id, string Name)[] jobs) => JsonSerializer.Serialize(new
    {
        offset = 0, limit = 100, totalFound = total, content = jobs.Select(j => new { id = j.Id, name = j.Name, releasedDate = "2026-12-20T10:00:00.000Z" }),
    });

    [Fact]
    public async Task SmartRecruiters_reads_all_pages_and_the_details_of_jobs_that_match_a_role()
    {
        var handler = new FakeHandler((request, _) => (HttpStatusCode.OK, request.RequestUri!.PathAndQuery switch
        {
            "/v1/companies/Acme/postings?limit=100&offset=0" => SmartPage(102, ("1", "Cloud Engineer"), ("2", "Cook")),
            "/v1/companies/Acme/postings?limit=100&offset=100" => SmartPage(102, ("3", "QA Engineer")),
            "/v1/companies/Acme/postings/1" => """
                {"id":"1","name":"Cloud Engineer","location":{"city":"Pune","country":"in","remote":false,"hybrid":true,"fullLocation":"Pune, MH, India"},
                 "department":{"id":5,"label":"Cloud"},"releasedDate":"2026-12-20T10:00:00.000Z","applyUrl":"https://jobs.smartrecruiters.com/Acme/1?oga=true",
                 "jobAd":{"sections":{"companyDescription":{"title":"Company","text":"<p>We are Acme</p>"},"jobDescription":{"title":"Job","text":"<p>Run it</p>"},"qualifications":{"title":"Needs"}}}}
                """,
            "/v1/companies/Acme/postings/3" => """
                {"id":"3","name":"QA Engineer","location":{"country":"pl","remote":true,"fullLocation":"Remote"},"postingUrl":"https://jobs.smartrecruiters.com/Acme/3"}
                """,
            var other => throw new InvalidOperationException(other),
        }));

        var result = await new SmartRecruitersBoard(Http(handler), new FakeJobs()).GetJobsAsync(new Company { AtsSlug = "Acme" }, default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(["1", "3"], result.Jobs.Select(j => j.ExternalId).Order());
        var first = result.Jobs.Single(j => j.ExternalId == "1");
        Assert.Equal(("Pune, MH, India", "Cloud", "hybrid", "https://jobs.smartrecruiters.com/Acme/1?oga=true"),
            (first.Location, first.Department, first.WorkMode, first.Url));
        Assert.Contains("We are Acme", first.DescriptionText);
        Assert.Contains("Run it", first.DescriptionText);
        Assert.DoesNotContain("<p>", first.DescriptionText);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), first.PostedAt);
        var third = result.Jobs.Single(j => j.ExternalId == "3");
        Assert.Equal(("remote", "PL"), (third.WorkMode, third.RemoteCountries!.Single()));
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task SmartRecruiters_answers_the_same_for_an_unknown_company_and_one_without_jobs()
    {
        var board = new SmartRecruitersBoard(Http(Always(SmartPage(0))), new FakeJobs());
        Assert.True((await board.GetJobsAsync(Acme, default)).IsSuccess);
        Assert.False((await board.CheckAsync(Acme, default)).Found);

        var handler = Always(SmartPage(4974, ("1", "Cloud Engineer")));
        Assert.Equal(new BoardCheck(true, 4974, null), await new SmartRecruitersBoard(Http(handler), new FakeJobs()).CheckAsync(Acme, default));
        Assert.Single(handler.Requests);
    }

    private static string WorkdayPage(int total, IEnumerable<(string Title, string Path)> jobs) => JsonSerializer.Serialize(new
    {
        total, jobPostings = jobs.Select(j => new { title = j.Title, externalPath = j.Path, locationsText = "2 Locations", postedOn = "Posted Today" }),
    });

    private const string WorkdayDetail = """
        {"jobPostingInfo":{"id":"x","title":"Platform Engineer","jobDescription":"<p>Build &#39;it&#39;</p>","location":"India, Hyderabad","additionalLocations":["India, Bengaluru"],
         "startDate":"2026-12-21","jobReqId":"JR7","externalUrl":"https://acme.wd5.myworkdayjobs.com/Careers/job/India-Hyderabad/Platform-Engineer_JR7",
         "jobRequisitionLocation":{"country":{"descriptor":"India","alpha2Code":"IN"}}}}
        """;

    private static int Offset(string body) => JsonDocument.Parse(body).RootElement.GetProperty("offset").GetInt32();

    [Fact]
    public async Task Workday_reads_all_pages_with_the_total_of_the_first_and_then_the_matching_details()
    {
        var handler = new FakeHandler((request, body) =>
        {
            if (request.Method == HttpMethod.Get) return (HttpStatusCode.OK, WorkdayDetail);
            return (HttpStatusCode.OK, Offset(body) switch
            {
                0 => WorkdayPage(41, Enumerable.Range(1, 20).Select(i => ($"Nurse {i}", $"/job/Pune/Nurse_JR10{i}"))),
                20 => WorkdayPage(0, [("Platform Engineer", "/job/India-Hyderabad/Platform-Engineer_JR7")]),
                40 => WorkdayPage(0, [("Cook", "/job/Pune/Cook_JR8")]),
                var other => throw new InvalidOperationException($"offset {other}"),
            });
        });

        var result = await new WorkdayBoard(Http(handler), new FakeJobs()).GetJobsAsync(AcmeWorkday, default);

        Assert.True(result.IsSuccess, result.Error);
        var job = Assert.Single(result.Jobs);
        Assert.Equal(("JR7", "Platform Engineer", "India, Hyderabad; India, Bengaluru", "Build 'it'"),
            (job.ExternalId, job.Title, job.Location, job.DescriptionText));
        Assert.Equal("https://acme.wd5.myworkdayjobs.com/Careers/job/India-Hyderabad/Platform-Engineer_JR7", job.Url);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero), job.PostedAt);
        Assert.Equal((HttpMethod.Post, "https://acme.wd5.myworkdayjobs.com/wday/cxs/acme/Careers/jobs",
            """{"appliedFacets":{},"limit":20,"offset":0,"searchText":""}"""), handler.Requests[0]);
        Assert.Equal("https://acme.wd5.myworkdayjobs.com/wday/cxs/acme/Careers/job/India-Hyderabad/Platform-Engineer_JR7",
            Assert.Single(handler.Requests, r => r.Method == HttpMethod.Get).Url);
    }

    [Fact]
    public async Task Workday_asks_for_at_most_60_details_six_at_a_time_and_not_again_for_stored_jobs()
    {
        var handler = new FakeHandler((request, body) => request.Method == HttpMethod.Get
            ? (HttpStatusCode.OK, WorkdayDetail)
            : (HttpStatusCode.OK, WorkdayPage(100, Enumerable.Range(Offset(body), 20).Select(i => ($"Engineer {i}", $"/job/Pune/Engineer_JR{i}")))));
        var known = new FakeJobs();
        known.Stored["JR0"] = "Engineer 0";
        known.Stored["JR999"] = "Engineer 999";

        var result = await new WorkdayBoard(Http(handler), known).GetJobsAsync(AcmeWorkday, default);

        Assert.Equal(60, result.Jobs.Count);
        Assert.Equal(60, handler.Requests.Count(r => r.Method == HttpMethod.Get));
        Assert.InRange(handler.MaxInFlight, 2, 6);
        Assert.Equal(["JR0"], result.StillOpen);
        Assert.DoesNotContain(result.Jobs, j => j.ExternalId == "JR0");
    }

    [Fact]
    public async Task Workday_fails_when_a_page_or_all_details_fail_but_not_when_a_job_is_just_gone()
    {
        static FakeHandler Handler(int brokenOffset, HttpStatusCode detail) => new((request, body) =>
        {
            if (request.Method == HttpMethod.Get) return (detail, "{}");
            var offset = Offset(body);
            return offset == brokenOffset
                ? (HttpStatusCode.Forbidden, "{}")
                : (HttpStatusCode.OK, WorkdayPage(21, [($"Engineer {offset}", $"/job/Engineer_JR{offset}")]));
        });
        static Task<JobSourceResult> Read(FakeHandler handler) => new WorkdayBoard(Http(handler), new FakeJobs()).GetJobsAsync(AcmeWorkday, default);

        var brokenPage = await Read(Handler(20, HttpStatusCode.OK));
        Assert.False(brokenPage.IsSuccess);
        Assert.Contains("403", brokenPage.Error);
        Assert.Equal(JobSourceFailure.ServerError, (await Read(Handler(-1, HttpStatusCode.InternalServerError))).Failure);
        Assert.True((await Read(Handler(-1, HttpStatusCode.NotFound))).IsSuccess);
    }

    [Fact]
    public async Task Workday_reads_one_page_at_a_time_and_keeps_what_it_has_when_it_is_told_to_slow_down()
    {
        var handler = new FakeHandler((request, body) =>
            request.Method == HttpMethod.Get ? (HttpStatusCode.OK, WorkdayDetail)
            : Offset(body) >= 40 ? (HttpStatusCode.TooManyRequests, "")
            : (HttpStatusCode.OK, WorkdayPage(2000, [(Offset(body) == 0 ? "Engineer" : "Cook", $"/job/X_JR{Offset(body)}")])));
        var known = new FakeJobs();
        known.Stored["JR20"] = "Cook";
        known.Stored["JR500"] = "Engineer";

        var result = await new WorkdayBoard(Http(handler), known).GetJobsAsync(AcmeWorkday, default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.False(result.IsWholeList);
        Assert.Equal("JR0", Assert.Single(result.Jobs).ExternalId);
        Assert.Equal(["JR20"], result.StillOpen);
        Assert.Equal([0, 20, 40, 40, 40], handler.Requests.Where(r => r.Method == HttpMethod.Post).Select(r => Offset(r.Body)));
        Assert.Equal(1, handler.MaxInFlight);
    }

    [Fact]
    public async Task Details_stop_at_the_first_refusal()
    {
        var handler = new FakeHandler((request, body) => request.Method == HttpMethod.Get
            ? (HttpStatusCode.TooManyRequests, "")
            : (HttpStatusCode.OK, WorkdayPage(20, Enumerable.Range(0, 20).Select(i => ($"Engineer {i}", $"/job/X_JR{i}")))));

        var result = await new WorkdayBoard(Http(handler), new FakeJobs()).GetJobsAsync(AcmeWorkday, default);

        Assert.Equal(JobSourceFailure.RateLimited, result.Failure);
        Assert.InRange(handler.Requests.Count(r => r.Method == HttpMethod.Get), 3, 18);
    }

    [Fact]
    public async Task Workday_never_calls_a_host_that_is_not_workday()
    {
        var handler = Always("{}");
        var result = await new WorkdayBoard(Http(handler), new FakeJobs())
            .GetJobsAsync(new Company { AtsSlug = "acme", AtsHost = "evil.example.com", AtsSite = "x" }, default);
        Assert.False(result.IsSuccess);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task An_unknown_board_is_not_tried_again_and_a_busy_one_is()
    {
        var missing = Always("""{"ok":false,"error":"Document not found"}""", HttpStatusCode.NotFound);
        var result = await new LeverBoard(Http(missing)).GetJobsAsync(Acme, default);
        Assert.Equal(JobSourceFailure.NotFound, result.Failure);
        Assert.Contains("Lever", result.Error);
        Assert.Single(missing.Requests);

        var busy = Always("", HttpStatusCode.TooManyRequests);
        Assert.Equal(JobSourceFailure.RateLimited, (await new AshbyBoard(Http(busy)).GetJobsAsync(Acme, default)).Failure);
        Assert.Equal(3, busy.Requests.Count);

        Assert.Equal(JobSourceFailure.BadResponse, (await new AshbyBoard(Http(Always("[]"))).GetJobsAsync(Acme, default)).Failure);
        Assert.Equal(JobSourceFailure.BadResponse, (await new LeverBoard(Http(Always("<html>"))).GetJobsAsync(Acme, default)).Failure);
    }

    [Fact]
    public async Task Each_company_is_read_from_its_own_kind_of_board()
    {
        var boards = new JobBoards([new LeverBoard(Http(Always("[]"))), new AshbyBoard(Http(Always("""{"jobs":[]}""")))]);
        Assert.True((await boards.GetJobsAsync(new Company { AtsType = JobApi.Lever, AtsSlug = "a" }, default)).IsSuccess);
        Assert.True((await boards.CheckAsync(new Company { AtsType = JobApi.Ashby, AtsSlug = "a" }, default)).Found);
        Assert.False((await boards.GetJobsAsync(new Company { AtsType = "other", AtsSlug = "a" }, default)).IsSuccess);
    }

    [Theory]
    [InlineData("https://boards.greenhouse.io/Stripe/jobs/123?gh_src=x", "greenhouse", "stripe", null, null)]
    [InlineData("https://job-boards.greenhouse.io/figma/jobs/1", "greenhouse", "figma", null, null)]
    [InlineData("https://jobs.lever.co/spotify/2f1/apply", "lever", "spotify", null, null)]
    [InlineData("https://jobs.ashbyhq.com/The%20Browser%20Company/1", "ashby", "The Browser Company", null, null)]
    [InlineData("http://jobs.smartrecruiters.com/BoschGroup/744-x", "smartrecruiters", "BoschGroup", null, null)]
    [InlineData("https://nvidia.wd5.myworkdayjobs.com/en-US/NVIDIAExternalCareerSite/job/x/y_JR1", "workday", "nvidia", "nvidia.wd5.myworkdayjobs.com", "NVIDIAExternalCareerSite")]
    [InlineData("https://Acme.wd103.myworkdayjobs.com/Careers", "workday", "acme", "acme.wd103.myworkdayjobs.com", "Careers")]
    public void Reads_the_board_from_a_link(string url, string type, string slug, string? host, string? site) =>
        Assert.Equal(new BoardLink(type, slug, host, site), BoardLink.Parse(url));

    [Theory]
    [InlineData(null)]
    [InlineData("not a link")]
    [InlineData("https://boards.greenhouse.io/")]
    [InlineData("https://boards.greenhouse.io/embed/job_app?token=1")]
    [InlineData("https://acme.wd5.myworkdayjobs.com/en-US")]
    [InlineData("https://jobs.lever.co.evil.com/acme/1")]
    [InlineData("https://www.linkedin.com/jobs/view/1")]
    [InlineData("ftp://jobs.lever.co/acme/1")]
    public void Other_links_have_no_board(string? url) => Assert.Null(BoardLink.Parse(url));
}
