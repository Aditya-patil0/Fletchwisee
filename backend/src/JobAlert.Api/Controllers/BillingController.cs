using JobAlert.Api.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>Paid plans through Razorpay payment pages and links. The plan changes only through the webhook.</summary>
[ApiController]
[Route("api/billing")]
public class BillingController(RazorpayWebhook webhook) : ControllerBase
{
    private const int WebhookMaxBytes = 256 * 1024;

    /// <summary>Razorpay's events. There is no session, so the signature is the proof that it is Razorpay.</summary>
    [AllowAnonymous]
    [RequestSizeLimit(WebhookMaxBytes)] // anyone can call it, so the body is read only up to a sensible size
    [HttpPost("razorpay/webhook")]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        var outcome = await webhook.HandleAsync(
            body, Request.Headers["X-Razorpay-Signature"].FirstOrDefault(), Request.Headers["X-Razorpay-Event-Id"].FirstOrDefault(), ct);
        return outcome switch
        {
            WebhookOutcome.BadSignature => BadRequest(),
            WebhookOutcome.NotConfigured => StatusCode(StatusCodes.Status503ServiceUnavailable),
            // Another request is applying this very event: a non-2xx makes Razorpay deliver it again.
            WebhookOutcome.Busy => StatusCode(StatusCodes.Status409Conflict),
            _ => Ok(),
        };
    }
}
