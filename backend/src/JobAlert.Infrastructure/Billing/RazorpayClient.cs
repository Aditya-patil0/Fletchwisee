using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using JobAlert.Core.Billing;
using Microsoft.Extensions.Options;

namespace JobAlert.Infrastructure.Billing;

/// <summary>Razorpay's REST API: creating and cancelling subscriptions. https://razorpay.com/docs/api/payments/subscriptions/</summary>
public sealed class RazorpayClient : IPaymentProvider
{
    /// <summary>Most cycles a subscription may run for (ten years). Razorpay needs a number.</summary>
    private const int TotalCount = 120;

    private readonly HttpClient _http;

    public RazorpayClient(HttpClient http, IOptions<RazorpayOptions> options)
    {
        var settings = options.Value;
        _http = http;
        _http.BaseAddress = new Uri("https://api.razorpay.com/v1/");
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.KeyId}:{settings.KeySecret}")));
    }

    public async Task<string> CreateSubscriptionAsync(
        string providerPlanId, Guid userId, string planCode, CancellationToken cancellationToken)
    {
        var body = new
        {
            plan_id = providerPlanId,
            total_count = TotalCount,
            customer_notify = 1,
            notes = new { user_id = userId.ToString(), plan_code = planCode },
        };
        using var document = await PostAsync("subscriptions", body, cancellationToken);
        return document.RootElement.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } value
            ? value
            : throw new PaymentProviderException("Razorpay answered without a subscription id.");
    }

    public async Task CancelAtPeriodEndAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        using var _ = await PostAsync($"subscriptions/{Uri.EscapeDataString(subscriptionId)}/cancel", new { cancel_at_cycle_end = 1 }, cancellationToken);
    }

    public async Task CancelNowAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        using var _ = await PostAsync($"subscriptions/{Uri.EscapeDataString(subscriptionId)}/cancel", new { cancel_at_cycle_end = 0 }, cancellationToken);
    }

    private async Task<JsonDocument> PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync(path, body, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new PaymentProviderException($"Razorpay answered {(int)response.StatusCode}: {Shorten(text)}");
            return JsonDocument.Parse(text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            throw new PaymentProviderException("Could not reach Razorpay.", ex);
        }
    }

    private static string Shorten(string text) => text.Length <= 300 ? text : text[..300];
}
