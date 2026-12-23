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

    /// <summary>The same ten years for a yearly plan.</summary>
    private const int YearlyTotalCount = 10;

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
            total_count = planCode.EndsWith(RazorpayOptions.YearlySuffix, StringComparison.OrdinalIgnoreCase) ? YearlyTotalCount : TotalCount,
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

    public async Task<ProviderSubscription> GetSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        using var document = await SendAsync(
            () => _http.GetAsync($"subscriptions/{Uri.EscapeDataString(subscriptionId)}", cancellationToken), cancellationToken);
        return document.RootElement.TryGetProperty("status", out var status) && status.GetString() is { Length: > 0 } value
            ? new ProviderSubscription(value, Time(document.RootElement, "current_start"), Time(document.RootElement, "current_end"))
            : throw new PaymentProviderException("Razorpay answered without a subscription status.");
    }

    /// <summary>Razorpay sends times as Unix seconds, or null.</summary>
    private static DateTimeOffset? Time(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    private Task<JsonDocument> PostAsync(string path, object body, CancellationToken cancellationToken) =>
        SendAsync(() => _http.PostAsJsonAsync(path, body, cancellationToken), cancellationToken);

    private static async Task<JsonDocument> SendAsync(Func<Task<HttpResponseMessage>> request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await request();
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
