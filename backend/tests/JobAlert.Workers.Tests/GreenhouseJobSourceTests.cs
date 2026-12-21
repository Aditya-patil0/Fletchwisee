using System.Net;
using System.Text;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

public class GreenhouseJobSourceTests
{
    private const string Sample = """
        {"jobs":[
          {"id":8332467,"title":"Account Executive, AI Sales","absolute_url":"https://stripe.com/jobs/search?gh_jid=8332467",
           "location":{"name":"Remote - India"},"first_published":"2026-11-06T10:32:55-05:00","updated_at":"2026-11-19T12:12:30-05:00",
           "content":"&lt;p&gt;Who we are &amp;amp; what we do&lt;/p&gt;","departments":[{"id":1,"name":"Sales"}],"offices":[]},
          {"id":2,"title":"Backend Engineer","absolute_url":"https://example.com/2","location":{"name":"Pune"},
           "updated_at":"2026-11-19T12:12:30+05:30","content":"","departments":[]},
          {"id":3,"title":"No link","absolute_url":"","location":{"name":"X"}},
          {"id":4,"title":"Bad scheme","absolute_url":"javascript:alert(1)","location":{"name":"X"}},
          {"title":"No id","absolute_url":"https://example.com/5"}
        ],"meta":{"total":5}}
        """;

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses = new();
        public List<Uri> Requests { get; } = [];
        public List<string?> UserAgents { get; } = [];

        public FakeHandler Then(HttpStatusCode code, string body = "{}", Action<HttpResponseMessage>? tweak = null)
        {
            _responses.Enqueue(() =>
            {
                var r = new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                tweak?.Invoke(r);
                return r;
            });
            return this;
        }

        public FakeHandler Throws(Exception ex) { _responses.Enqueue(() => throw ex); return this; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            UserAgents.Add(request.Headers.UserAgent.ToString());
            return Task.FromResult(_responses.Dequeue()());
        }
    }

    private static GreenhouseJobSource Source(FakeHandler handler, Action<GreenhouseOptions>? tweak = null)
    {
        var o = new GreenhouseOptions { BackoffBaseMs = 1, Retries = 3, TimeoutSec = 5 };
        tweak?.Invoke(o);
        return new GreenhouseJobSource(new HttpClient(handler), Options.Create(o), NullLogger<GreenhouseJobSource>.Instance);
    }

    private static readonly Company Stripe = new() { Id = 1, Name = "Stripe", AtsSlug = "stripe" };

    [Fact]
    public async Task Parses_jobs_and_skips_rows_that_cannot_be_used()
    {
        var handler = new FakeHandler().Then(HttpStatusCode.OK, Sample);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Jobs.Count);

        var first = result.Jobs[0];
        Assert.Equal("8332467", first.ExternalId);
        Assert.Equal("Account Executive, AI Sales", first.Title);
        Assert.Equal("Remote - India", first.Location);
        Assert.Equal("Sales", first.Department);
        Assert.Equal("remote", first.WorkMode);
        Assert.Equal("Who we are & what we do", first.DescriptionText);
        Assert.Equal(DateTimeOffset.Parse("2026-11-06T10:32:55-05:00"), first.PostedAt);
        Assert.Equal("https://stripe.com/jobs/search?gh_jid=8332467", first.Url);

        // No first_published: updated_at is used. Empty content gives no description.
        var second = result.Jobs[1];
        Assert.Equal(DateTimeOffset.Parse("2026-11-19T12:12:30+05:30"), second.PostedAt);
        Assert.Null(second.DescriptionText);
        Assert.Null(second.Department);
        Assert.Equal("unknown", second.WorkMode);
    }

    [Fact]
    public async Task Asks_for_the_board_with_content_and_sends_a_user_agent()
    {
        var handler = new FakeHandler().Then(HttpStatusCode.OK, """{"jobs":[]}""");

        await Source(handler).GetJobsAsync(new Company { AtsSlug = "a b/c" }, default);

        Assert.Equal("https://boards-api.greenhouse.io/v1/boards/a%20b%2Fc/jobs?content=true", handler.Requests.Single().AbsoluteUri);
        Assert.Contains("Fletchwisee", handler.UserAgents.Single());
    }

    [Fact]
    public async Task Long_descriptions_are_cut()
    {
        var long_ = new string('x', 500);
        var handler = new FakeHandler().Then(HttpStatusCode.OK,
            $$"""{"jobs":[{"id":1,"title":"T","absolute_url":"https://e.com/1","content":"{{long_}}"}]}""");

        var result = await Source(handler, o => o.DescriptionMaxChars = 100).GetJobsAsync(Stripe, default);

        Assert.Equal(100, result.Jobs.Single().DescriptionText!.Length);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Retries_429_and_5xx_then_succeeds(HttpStatusCode first)
    {
        var handler = new FakeHandler()
            .Then(first, tweak: r => { if (first == HttpStatusCode.TooManyRequests) r.Headers.RetryAfter = new(TimeSpan.Zero); })
            .Then(first, tweak: r => { if (first == HttpStatusCode.TooManyRequests) r.Headers.RetryAfter = new(TimeSpan.Zero); })
            .Then(HttpStatusCode.OK, Sample);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task A_retry_after_date_in_the_past_does_not_break_the_wait()
    {
        var handler = new FakeHandler()
            .Then(HttpStatusCode.TooManyRequests, tweak: r => r.Headers.RetryAfter = new(DateTimeOffset.UtcNow.AddMinutes(-5)))
            .Then(HttpStatusCode.OK, Sample);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Nul_characters_are_removed_because_postgres_cannot_store_them()
    {
        var handler = new FakeHandler().Then(HttpStatusCode.OK,
            """{"jobs":[{"id":1,"title":"Back\u0000end","absolute_url":"https://e.com/1","location":{"name":"Pu\u0000ne"},"departments":[{"name":"E\u0000ng"}],"content":"a\u0000b"}]}""");

        var job = (await Source(handler).GetJobsAsync(Stripe, default)).Jobs.Single();

        Assert.Equal("Backend", job.Title);
        Assert.Equal("Pune", job.Location);
        Assert.Equal("Eng", job.Department);
        Assert.Equal("ab", job.DescriptionText);
    }

    [Fact]
    public async Task Gives_up_after_the_retry_limit()
    {
        var handler = new FakeHandler();
        for (var i = 0; i < 4; i++) handler.Then(HttpStatusCode.InternalServerError);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.Equal(JobSourceFailure.ServerError, result.Failure);
        Assert.Equal(4, handler.Requests.Count); // the first try and 3 retries
    }

    [Fact]
    public async Task Rate_limit_that_never_clears_is_reported_as_rate_limited()
    {
        var handler = new FakeHandler();
        for (var i = 0; i < 2; i++)
            handler.Then(HttpStatusCode.TooManyRequests, tweak: r => r.Headers.RetryAfter = new(TimeSpan.Zero));

        var result = await Source(handler, o => o.Retries = 1).GetJobsAsync(Stripe, default);

        Assert.Equal(JobSourceFailure.RateLimited, result.Failure);
    }

    [Fact]
    public async Task A_missing_board_is_not_retried()
    {
        var handler = new FakeHandler().Then(HttpStatusCode.NotFound);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.Equal(JobSourceFailure.NotFound, result.Failure);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Other_4xx_is_not_retried()
    {
        var handler = new FakeHandler().Then(HttpStatusCode.Forbidden);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.Equal(JobSourceFailure.BadResponse, result.Failure);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"other":[]}""")]
    [InlineData("""{"jobs":"x"}""")]
    public async Task An_answer_in_the_wrong_shape_is_a_bad_response(string body)
    {
        var handler = new FakeHandler().Then(HttpStatusCode.OK, body);

        var result = await Source(handler).GetJobsAsync(Stripe, default);

        Assert.Equal(JobSourceFailure.BadResponse, result.Failure);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Connection_errors_are_retried_then_reported()
    {
        var handler = new FakeHandler()
            .Throws(new HttpRequestException("connection reset"))
            .Then(HttpStatusCode.OK, Sample);
        Assert.True((await Source(handler).GetJobsAsync(Stripe, default)).IsSuccess);

        var failing = new FakeHandler();
        for (var i = 0; i < 2; i++) failing.Throws(new HttpRequestException("down"));
        var result = await Source(failing, o => o.Retries = 1).GetJobsAsync(Stripe, default);
        Assert.Equal(JobSourceFailure.Network, result.Failure);
    }

    [Fact]
    public async Task A_timeout_is_retried_then_reported()
    {
        var handler = new FakeHandler();
        for (var i = 0; i < 2; i++) handler.Throws(new TaskCanceledException("timeout"));

        var result = await Source(handler, o => o.Retries = 1).GetJobsAsync(Stripe, default);

        Assert.Equal(JobSourceFailure.Timeout, result.Failure);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new FakeHandler().Throws(new OperationCanceledException(cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Source(handler).GetJobsAsync(Stripe, cts.Token));
    }
}
