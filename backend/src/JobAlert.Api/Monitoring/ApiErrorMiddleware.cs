using JobAlert.Infrastructure.Monitoring;

namespace JobAlert.Api.Monitoring;

/// <summary>
/// Records every request that ends in a server error (500 or above, or an exception) in <see cref="ApiErrorLog"/>, so
/// the health monitor can alert the admins. The exception still goes on to the normal error handling. Health checks
/// are left out: a 503 there means the database is down, which a flood of calls must not turn into admin emails.
/// Two things are not errors of the API: a request that is itself wrong, such as a body that is too large, which is
/// answered with its 4xx here, and a 503, with which the API says that a feature (payments, sign-in) is not set up.
/// </summary>
public sealed class ApiErrorMiddleware(RequestDelegate next, ApiErrorLog errors)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/health") || path.StartsWithSegments("/api/health"))
        {
            await next(context);
            return;
        }

        try
        {
            await next(context);
        }
        catch (BadHttpRequestException ex) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = ex.StatusCode;
            return;
        }
        catch (Exception ex) when (!context.RequestAborted.IsCancellationRequested)
        {
            errors.Record(context.Request.Method, context.Request.Path, 500, $"{ex.GetType().Name}: {ex.Message}");
            throw;
        }

        if (context.Response.StatusCode is >= 500 and not StatusCodes.Status503ServiceUnavailable)
            errors.Record(context.Request.Method, context.Request.Path, context.Response.StatusCode, null);
    }
}
