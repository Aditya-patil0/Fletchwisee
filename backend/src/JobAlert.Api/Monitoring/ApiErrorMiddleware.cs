using JobAlert.Infrastructure.Monitoring;

namespace JobAlert.Api.Monitoring;

/// <summary>
/// Records every request that ends in a server error (500 or above, or an exception) in <see cref="ApiErrorLog"/>, so
/// the health monitor can alert the admins. The exception still goes on to the normal error handling.
/// </summary>
public sealed class ApiErrorMiddleware(RequestDelegate next, ApiErrorLog errors)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (!context.RequestAborted.IsCancellationRequested)
        {
            errors.Record(context.Request.Method, context.Request.Path, 500, $"{ex.GetType().Name}: {ex.Message}");
            throw;
        }

        if (context.Response.StatusCode >= 500)
            errors.Record(context.Request.Method, context.Request.Path, context.Response.StatusCode, null);
    }
}
