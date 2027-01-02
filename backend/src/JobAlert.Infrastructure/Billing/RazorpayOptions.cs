namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// Razorpay settings. Plans are paid on Razorpay payment pages or links, so the only thing the API needs is the secret
/// that proves a webhook came from Razorpay.
/// </summary>
public class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    /// <summary>
    /// A year costs this many months. Only the admin's "where each payment goes" table still shows a yearly price;
    /// payment links are monthly only.
    /// </summary>
    public const int YearlyPriceMonths = 10;

    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>True when the webhook secret is real, not empty or the placeholder of .env.example.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(WebhookSecret)
        && !WebhookSecret.StartsWith("dummy-", StringComparison.OrdinalIgnoreCase)
        && !WebhookSecret.StartsWith('<');
}
