using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using JobAlert.Api.Billing;
using JobAlert.Api.Profile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

/// <summary>Paid plans through Razorpay. The plan changes only through the webhook.</summary>
[ApiController]
[Route("api/billing")]
public class BillingController(BillingService billing, DashboardReader dashboard) : ControllerBase
{
    private const int WebhookMaxBytes = 256 * 1024;

    /// <param name="Period">monthly (the default) or yearly.</param>
    public record SubscribeRequest(string? Plan, string? Period = null);

    /// <summary>Starts a monthly or yearly subscription and returns what Razorpay's checkout needs. Nothing is charged yet.</summary>
    [HttpPost("subscribe")]
    [EnableRateLimiting(RateLimits.Subscribe)]
    public async Task<ActionResult<SubscribeResult>> Subscribe(SubscribeRequest request, CancellationToken ct) =>
        this.ToResult(await billing.SubscribeAsync(User.GetUserId(), request.Plan, request.Period, ct));

    /// <summary>Stops renewal at the end of the paid period, and returns the new dashboard.</summary>
    [HttpPost("cancel")]
    public async Task<ActionResult<Dashboard>> Cancel(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var result = await billing.CancelAsync(userId, ct);
        if (result.Title is not null) return Problem(statusCode: result.Status, title: result.Title);
        return await dashboard.GetAsync(userId, ct);
    }

    /// <summary>Razorpay's events. There is no session, so the signature is the proof that it is Razorpay.</summary>
    [AllowAnonymous]
    [RequestSizeLimit(WebhookMaxBytes)] // anyone can call it, so the body is read only up to a sensible size
    [HttpPost("razorpay/webhook")]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        var outcome = await billing.HandleWebhookAsync(
            body, Request.Headers["X-Razorpay-Signature"].FirstOrDefault(), Request.Headers["X-Razorpay-Event-Id"].FirstOrDefault(), ct);
        return outcome switch
        {
            WebhookOutcome.BadSignature => BadRequest(),
            WebhookOutcome.NotConfigured => StatusCode(StatusCodes.Status503ServiceUnavailable),
            _ => Ok(),
        };
    }
}
