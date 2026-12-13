using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobAlert.Api.Email;
using JobAlert.Infrastructure.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Controllers;

/// <summary>
/// The address set in Brevo under Transactional, Settings, Webhooks: <c>{App:PublicUrl}/api/webhooks/brevo?key={Email:WebhookKey}</c>.
/// No session: the secret key in the address is the proof. Brevo sends one event per call, as a JSON object; a list
/// is accepted too.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/webhooks/brevo")]
public class BrevoWebhookController(BrevoEvents events, IOptions<EmailOptions> email) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>204 when handled or ignored, 404 when no key is set (the webhook is off), 401 for a wrong key.</summary>
    [HttpPost]
    public async Task<IActionResult> Receive([FromQuery] string? key, [FromBody] JsonElement body, CancellationToken ct)
    {
        var expected = email.Value.WebhookKey;
        if (string.IsNullOrEmpty(expected)) return NotFound();
        if (key is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(expected)))
            return Unauthorized();

        var list = body.ValueKind == JsonValueKind.Array ? body.EnumerateArray().ToList() : [body];
        foreach (var item in list.Take(100))
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var e = item.Deserialize<BrevoEvent>(Json);
            if (e is not null) await events.HandleAsync(e, ct);
        }
        // Always 204 for a known caller, so Brevo does not retry events we chose to ignore.
        return NoContent();
    }
}
