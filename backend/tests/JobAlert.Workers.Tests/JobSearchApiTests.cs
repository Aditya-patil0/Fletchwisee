using System.Net;
using System.Text;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs.Search;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace JobAlert.Workers.Tests;

/// <summary>The three clients, against answers in the form the services give. No network and no real keys.</summary>
public class JobSearchApiTests
{
    private const string Key = "secret-key/1234";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 6, 0, 0, TimeSpan.Zero);
    private static readonly JobApiKeys Keys = new("app-7", Key);
    private static readonly JobSearch India = new("data analyst", "India", 3, 50);

    private sealed class FakeHandler(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        private int _next;
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            var (status, body) = answers[Math.Min(_next++, answers.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static JobSearchHttp Http(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new JobApiOptions { BackoffBaseMs = 1 }));

    private static GoogleJobsApi Google(HttpMessageHandler handler) => new(Http(handler), new FakeTimeProvider(Now));

    [Fact]
    public async Task Adzuna_reads_the_jobs_of_one_country()
    {
        var handler = new FakeHandler((HttpStatusCode.OK, """
            {"results":[
              {"id":"1","title":"<strong>Data</strong> Analyst","company":{"display_name":"Acme"},"location":{"display_name":"Pune, Maharashtra"},
               "created":"2026-12-20T10:00:00Z","redirect_url":"https://www.adzuna.in/land/ad/1","description":"SQL &amp; dashboards…"},
              {"id":"2","title":"Remote Data Analyst","company":{},"location":{"display_name":"India"},"redirect_url":"https://www.adzuna.in/land/ad/2"},
              {"id":"3","title":"No link","redirect_url":"javascript:alert(1)"},
              {"id":"4","redirect_url":"https://www.adzuna.in/land/ad/4"}
            ]}
            """));

        var result = await new AdzunaApi(Http(handler)).SearchAsync(India with { Place = "in" }, Keys, default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(2, result.Jobs.Count);
        var (first, second) = (result.Jobs[0], result.Jobs[1]);
        Assert.Equal(("Acme", "Data Analyst", "Pune, Maharashtra", "unknown"), (first.Company, first.Job.Title, first.Job.Location, first.Job.WorkMode));
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), first.Job.PostedAt);
        Assert.Equal("SQL & dashboards…", first.Job.DescriptionText);
        Assert.Equal(("", "remote"), (second.Company, second.Job.WorkMode));
        Assert.Equal(["IN"], second.Job.RemoteCountries!); // from the country that was searched
        Assert.Equal(
            "https://api.adzuna.com/v1/api/jobs/in/search/1?app_id=app-7&app_key=secret-key%2F1234&results_per_page=50&what=data%20analyst&max_days_old=3&sort_by=date&content-type=application/json",
            handler.Requests.Single().RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Google_jobs_reads_relative_dates_the_link_to_apply_and_where_a_remote_job_is_open_to()
    {
        var handler = new FakeHandler((HttpStatusCode.OK, """
            {"jobs_results":[
              {"title":"AI Engineer","company_name":"Acme","location":"Bengaluru, Karnataka, India","description":"Build agents","share_link":"https://google.com/s/1",
               "detected_extensions":{"posted_at":"2 days ago"},"apply_options":[{"title":"LinkedIn","link":"https://linkedin.com/jobs/1"}]},
              {"title":"ML Engineer","company_name":"Beta","location":"Anywhere","share_link":"https://google.com/s/2","detected_extensions":{"posted_at":"5 hours ago","work_from_home":true}}
            ]}
            """));

        var result = await Google(handler).SearchAsync(India, Keys, default);

        Assert.Equal(["https://linkedin.com/jobs/1", "https://google.com/s/2"], result.Jobs.Select(j => j.Job.Url));
        Assert.Equal([Now.AddDays(-2), Now.AddHours(-5)], result.Jobs.Select(j => j.Job.PostedAt!.Value));
        Assert.Equal(["unknown", "remote"], result.Jobs.Select(j => j.Job.WorkMode));
        Assert.Equal(["IN"], result.Jobs[1].Job.RemoteCountries!); // "Anywhere" in a search for India
        Assert.Contains("q=data%20analyst%20jobs%20in%20India", handler.Requests.Single().RequestUri!.AbsoluteUri);
    }

    [Theory]
    [InlineData("just posted", 0)]
    [InlineData("today", 0)]
    [InlineData("Yesterday", 24)]
    [InlineData("30+ days ago", 30 * 24)]
    [InlineData("2 weeks ago", 14 * 24)]
    [InlineData("1 month ago", 30 * 24)]
    public void Google_jobs_dates(string text, int hoursAgo) =>
        Assert.Equal(Now.AddHours(-hoursAgo), GoogleJobsApi.PostedAt(text, Now));

    [Theory]
    [InlineData(null)]
    [InlineData("Full-time")]
    public void An_unknown_date_stays_unknown(string? text) => Assert.Null(GoogleJobsApi.PostedAt(text, Now));

    [Fact]
    public async Task Google_jobs_without_a_result_is_no_failure_but_another_error_is()
    {
        var none = await Google(new FakeHandler((HttpStatusCode.OK, """{"error":"Google hasn't returned any results for this query."}"""))).SearchAsync(India, Keys, default);
        Assert.True(none.IsSuccess);
        Assert.Empty(none.Jobs);

        var broken = await Google(new FakeHandler((HttpStatusCode.OK, """{"error":"Unsupported location."}"""))).SearchAsync(India, Keys, default);
        Assert.Equal(JobSourceFailure.BadResponse, broken.Failure);
        Assert.Contains("Unsupported location.", broken.Error);
    }

    private const string JSearchJobs = """
            [
              {"job_id":"x","job_title":"Business Analyst","employer_name":"Acme","job_city":"Pune","job_state":"Maharashtra","job_country":"IN","job_is_remote":false,
               "job_posted_at_datetime_utc":"2026-12-20T00:00:00.000Z","job_apply_link":"https://acme.com/jobs/1","job_description":"Reports"},
              {"job_title":"Data Analyst","employer_name":"Beta","job_country":"US","job_is_remote":true,"job_apply_link":"https://beta.com/jobs/1"}
            ]
        """;

    [Theory]
    [InlineData("""{"status":"OK","request_id":"r1","data":{"jobs":@,"cursor":"next"}}""")]
    [InlineData("""{"status":"OK","request_id":"r1","data":@}""")]
    public async Task JSearch_sends_the_key_as_a_header_and_reads_its_jobs(string answer)
    {
        var handler = new FakeHandler((HttpStatusCode.OK, answer.Replace("@", JSearchJobs)));

        var result = await new JSearchApi(Http(handler)).SearchAsync(India, Keys, default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(2, result.Jobs.Count);
        var first = result.Jobs[0];
        Assert.Equal(("Acme", "Business Analyst", "https://acme.com/jobs/1", "Reports"),
            (first.Company, first.Job.Title, first.Job.Url, first.Job.DescriptionText));
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), first.Job.PostedAt);
        Assert.Equal("Pune, Maharashtra, IN", first.Job.Location);
        Assert.Equal(("remote", "US"), (result.Jobs[1].Job.WorkMode, result.Jobs[1].Job.RemoteCountries!.Single()));
        var request = handler.Requests.Single();
        Assert.Equal(Key, request.Headers.GetValues("X-RapidAPI-Key").Single());
        Assert.DoesNotContain("secret-key", request.RequestUri!.AbsoluteUri);
        Assert.Equal("https://jsearch.p.rapidapi.com/search-v2?query=data%20analyst%20jobs%20in%20India&page=1&num_pages=1&date_posted=3days&country=in",
            request.RequestUri.AbsoluteUri);
    }

    [Theory]
    [InlineData("Remote", 1, "today")]
    [InlineData("Europe", 7, "week")]
    [InlineData("Atlantis", 3, "3days")]
    public async Task JSearch_leaves_the_country_out_when_the_place_is_not_one_country(string place, int maxAgeDays, string posted)
    {
        var handler = new FakeHandler((HttpStatusCode.OK, """{"data":[]}"""));

        await new JSearchApi(Http(handler)).SearchAsync(India with { Place = place, MaxAgeDays = maxAgeDays }, Keys, default);

        var query = handler.Requests.Single().RequestUri!.Query;
        Assert.DoesNotContain("country=", query);
        Assert.EndsWith($"&date_posted={posted}", query);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"data":null}""")]
    [InlineData("""{"data":{}}""")]
    [InlineData("""{"data":{"jobs":null}}""")]
    [InlineData("""{"status":"OK","data":"none"}""")]
    public async Task JSearch_says_so_when_the_answer_has_no_list_of_jobs(string answer)
    {
        var result = await new JSearchApi(Http(new FakeHandler((HttpStatusCode.OK, answer)))).SearchAsync(India, Keys, default);

        Assert.Equal((JobSourceFailure.BadResponse, "JSearch: unexpected response shape"), (result.Failure, result.Error));
    }

    [Fact]
    public async Task JSearch_reads_jobs_with_missing_or_odd_fields()
    {
        var result = await new JSearchApi(Http(new FakeHandler((HttpStatusCode.OK, """
            {"data":{"jobs":[
              null, 5, {},
              {"job_title":"No link"},
              {"job_title":"Data Analyst","job_apply_link":"https://acme.com/1"},
              {"job_title":"AI Engineer","job_apply_link":"https://acme.com/2","employer_name":null,"job_city":7,"job_state":null,"job_country":{},
               "job_is_remote":"yes","job_posted_at_datetime_utc":"soon","job_description":[],"apply_options":{}}
            ]}}
            """)))).SearchAsync(India, Keys, default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(["Data Analyst", "AI Engineer"], result.Jobs.Select(j => j.Job.Title));
        Assert.All(result.Jobs, j => Assert.Equal(("", null, null), (j.Company, j.Job.Location, j.Job.PostedAt)));
    }

    [Fact]
    public async Task The_same_job_has_the_same_id_in_every_api()
    {
        static FoundJob Job(string title, string location, string company = "Acme") =>
            FoundJobs.Create(company, title, location, "https://e.com", null, null, false, [])!;

        Assert.Equal(Job("Data Analyst", "Bangalore, Karnataka").Job.ExternalId, Job("Data  analyst", "Bengaluru, India").Job.ExternalId);
        Assert.NotEqual(Job("Data Analyst", "Pune").Job.ExternalId, Job("Data Analyst", "Mumbai").Job.ExternalId);
        Assert.NotEqual(Job("C++ Developer", "Pune").Job.ExternalId, Job("C# Developer", "Pune").Job.ExternalId);
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("Acme Technologies Pvt. Ltd.", "acme technologies")]
    [InlineData("ACME Technologies", "acme technologies")]
    [InlineData("Stripe, Inc.", "stripe")]
    [InlineData("Limited", "limited")]
    [InlineData("  ", "")]
    public void Company_names_are_compared_without_their_legal_form(string name, string key) =>
        Assert.Equal(key, FoundJobs.CompanyKey(name));

    [Fact]
    public async Task A_refused_key_is_not_tried_again_and_no_error_text_shows_a_key()
    {
        var handler = new FakeHandler((HttpStatusCode.Unauthorized, $$"""{"error":"Invalid API key {{Key}} for app-7."}"""));

        var result = await Google(handler).SearchAsync(India, Keys, default);

        Assert.Equal(JobSourceFailure.KeyRefused, result.Failure);
        Assert.Single(handler.Requests);
        Assert.Contains("answered 401 (check the key)", result.Error);
        Assert.DoesNotContain("secret-key", result.Error);
        Assert.DoesNotContain("app-7", result.Error);
    }

    [Fact]
    public async Task A_busy_api_is_tried_again_and_a_used_up_limit_is_reported()
    {
        var busy = new FakeHandler((HttpStatusCode.BadGateway, "<html>"), (HttpStatusCode.OK, """{"data":[]}"""));
        Assert.True((await new JSearchApi(Http(busy)).SearchAsync(India, Keys, default)).IsSuccess);
        Assert.Equal(2, busy.Requests.Count);

        var limited = new FakeHandler((HttpStatusCode.TooManyRequests, """{"message":"You have exceeded the MONTHLY quota."}"""));
        var result = await new JSearchApi(Http(limited)).SearchAsync(India, Keys, default);
        Assert.Equal(JobSourceFailure.RateLimited, result.Failure);
        Assert.Equal(3, limited.Requests.Count);
        Assert.Contains("the limit of the account is reached", result.Error);
        Assert.Contains("MONTHLY quota", result.Error);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    public async Task An_answer_in_another_form_is_a_failure(string body)
    {
        var result = await new AdzunaApi(Http(new FakeHandler((HttpStatusCode.OK, body)))).SearchAsync(India, Keys, default);
        Assert.Equal(JobSourceFailure.BadResponse, result.Failure);
    }

    private const string BrightDataAnswer = """
        {"general":{"search_engine":"google","search_type":"jobs"},"jobs":{"items":[
          {"title":"Data Analyst","company":"Acme","location":"Pune, Maharashtra, India","source":"via Acme","link":"https://www.google.com/search?ibp=htl;jobs&q=1",
           "date":"2 days ago","employment_type":"Full-time","description":"Reports and dashboards",
           "postings":[{"link":"https://www.linkedin.com/jobs/view/1","site":"linkedin.com","source":"LinkedIn"},{"link":"https://jobs.lever.co/acme/1","source":"Acme"}]},
          {"title":"Business Analyst","company":"Beta","location":"Anywhere","link":"https://www.google.com/search?ibp=htl;jobs&q=2","date":"5 hours ago"},
          {"company":"No title","link":"https://www.google.com/search?q=3"}
        ]}}
        """;

    private sealed class BodyHandler(HttpStatusCode status, string answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return new HttpResponseMessage(status) { Content = new StringContent(answer) };
        }
    }

    private static BrightDataApi BrightData(HttpMessageHandler handler) => new(Http(handler), new FakeTimeProvider(Now));

    [Fact]
    public async Task Bright_data_posts_the_google_jobs_search_and_reads_its_jobs()
    {
        var handler = new BodyHandler(HttpStatusCode.OK, BrightDataAnswer);

        var result = await BrightData(handler).SearchAsync(India, new JobApiKeys(null, Key), default);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(2, result.Jobs.Count);
        var (first, second) = (result.Jobs[0], result.Jobs[1]);
        Assert.Equal(("Acme", "Data Analyst", "Pune, Maharashtra, India", "Reports and dashboards"),
            (first.Company, first.Job.Title, first.Job.Location, first.Job.DescriptionText));
        Assert.Equal("https://www.linkedin.com/jobs/view/1", first.Job.Url);
        Assert.Contains("https://jobs.lever.co/acme/1", first.ApplyLinks!);
        Assert.Equal(Now.AddDays(-2), first.Job.PostedAt);
        Assert.Equal("https://www.google.com/search?ibp=htl;jobs&q=2", second.Job.Url);

        var (request, body) = handler.Requests.Single();
        Assert.Equal((HttpMethod.Post, "https://ub.api.brightdata.com/request"), (request.Method, request.RequestUri!.AbsoluteUri));
        Assert.Equal($"Bearer {Key}", request.Headers.GetValues("Authorization").Single());
        var sent = System.Text.Json.JsonDocument.Parse(body).RootElement;
        Assert.Equal(("serp_api1", "raw"), (sent.GetProperty("zone").GetString(), sent.GetProperty("format").GetString()));
        var url = sent.GetProperty("url").GetString()!;
        Assert.StartsWith("https://www.google.com/search?q=", url);
        Assert.Contains("ibp=htl%3Bjobs", url);
        Assert.Contains("gl=in", url);
        Assert.Contains("brd_json=1", url);

        await BrightData(handler).SearchAsync(India, new JobApiKeys("my_zone", Key), default);
        Assert.Contains("my_zone", handler.Requests[1].Body);
    }

    [Fact]
    public async Task Bright_data_without_jobs_is_no_failure_and_a_refused_key_says_so()
    {
        var none = await BrightData(new BodyHandler(HttpStatusCode.OK, """{"general":{"search_type":"jobs"}}""")).SearchAsync(India, Keys, default);
        Assert.True(none.IsSuccess, none.Error);
        Assert.Empty(none.Jobs);

        var refused = await BrightData(new BodyHandler(HttpStatusCode.Unauthorized, "Invalid credentials")).SearchAsync(India, Keys, default);
        Assert.Equal(JobSourceFailure.KeyRefused, refused.Failure);
        Assert.Contains("Invalid credentials", refused.Error);
        Assert.DoesNotContain(Key, refused.Error);
    }

    [Fact]
    public async Task Every_try_counts_as_a_call_and_there_are_never_more_than_allowed()
    {
        var busy = new FakeHandler((HttpStatusCode.BadGateway, ""), (HttpStatusCode.OK, """{"data":[]}"""));
        Assert.Equal(2, (await new JSearchApi(Http(busy)).SearchAsync(India, Keys, default)).Calls);

        var down = new FakeHandler((HttpStatusCode.BadGateway, ""));
        Assert.Equal(2, (await new JSearchApi(Http(down)).SearchAsync(India with { MaxCalls = 2 }, Keys, default)).Calls);
        Assert.Equal(2, down.Requests.Count);
    }

    [Fact]
    public async Task Google_jobs_and_jsearch_keep_the_links_to_apply()
    {
        var google = await Google(new FakeHandler((HttpStatusCode.OK, """
            {"jobs_results":[{"title":"AI Engineer","company_name":"Acme","apply_options":[{"link":"https://linkedin.com/1"},{"link":"https://jobs.lever.co/acme/1"}]}]}
            """))).SearchAsync(India, Keys, default);
        Assert.Contains("https://jobs.lever.co/acme/1", google.Jobs.Single().ApplyLinks!);

        var jsearch = await new JSearchApi(Http(new FakeHandler((HttpStatusCode.OK, """
            {"data":[{"job_id":"1","job_title":"AI Engineer","employer_name":"Acme","job_apply_link":"https://linkedin.com/1","apply_options":[{"publisher":"Acme","apply_link":"https://jobs.ashbyhq.com/acme/1"}]}]}
            """)))).SearchAsync(India, Keys, default);
        Assert.Contains("https://jobs.ashbyhq.com/acme/1", jsearch.Jobs.Single().ApplyLinks!);
    }
}
