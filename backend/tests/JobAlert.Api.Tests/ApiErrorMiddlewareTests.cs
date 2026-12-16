using JobAlert.Api.Monitoring;
using JobAlert.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;

namespace JobAlert.Api.Tests;

/// <summary>The record of API server errors that the health monitor alerts on.</summary>
public class ApiErrorMiddlewareTests
{
    private static DefaultHttpContext Request(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = path;
        return context;
    }

    [Fact]
    public async Task Records_exceptions_and_server_errors_but_not_client_errors()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var log = new ApiErrorLog(clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ApiErrorMiddleware(_ => throw new InvalidOperationException("boom"), log).InvokeAsync(Request("/api/me")));
        await new ApiErrorMiddleware(c => { c.Response.StatusCode = 502; return Task.CompletedTask; }, log).InvokeAsync(Request("/api/billing/subscribe"));
        await new ApiErrorMiddleware(c => { c.Response.StatusCode = 404; return Task.CompletedTask; }, log).InvokeAsync(Request("/api/nothing"));
        await new ApiErrorMiddleware(c => { c.Response.StatusCode = 503; return Task.CompletedTask; }, log).InvokeAsync(Request("/api/billing/subscribe")); // not set up
        var tooLarge = Request("/api/billing/razorpay/webhook");
        await new ApiErrorMiddleware(_ => throw new BadHttpRequestException("Request body too large.", 413), log).InvokeAsync(tooLarge);
        Assert.Equal(413, tooLarge.Response.StatusCode);
        // A health check that finds the database down is not an API error.
        await new ApiErrorMiddleware(c => { c.Response.StatusCode = 503; return Task.CompletedTask; }, log).InvokeAsync(Request("/api/health"));

        var errors = log.Since(clock.GetUtcNow().AddMinutes(-1));
        Assert.Equal(2, errors.Count);
        Assert.Equal(("/api/me", 500, "InvalidOperationException: boom"), (errors[0].Path, errors[0].Status, errors[0].Error));
        Assert.Equal(("/api/billing/subscribe", 502), (errors[1].Path, errors[1].Status));

        // Errors older than a day are dropped when the next one comes in.
        clock.Advance(TimeSpan.FromHours(25));
        log.Record("GET", "/api/dashboard", 500, null);
        Assert.Single(log.Since(DateTimeOffset.MinValue));
    }
}
