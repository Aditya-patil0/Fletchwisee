namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// Razorpay settings. <see cref="Plans"/> maps our plan code (pro, premium) to the plan id made in the Razorpay
/// dashboard. A plan that is not listed cannot be bought, so leaving premium out hides it.
/// </summary>
public class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    public string KeyId { get; set; } = string.Empty;
    public string KeySecret { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public Dictionary<string, string> Plans { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the keys are real, not empty or the placeholders of .env.example.</summary>
    public bool IsConfigured => Real(KeyId) && Real(KeySecret) && Real(WebhookSecret);

    /// <summary>The plan codes that can be bought now.</summary>
    public IReadOnlyList<string> AvailablePlans =>
        IsConfigured ? Plans.Where(p => Real(p.Value)).Select(p => p.Key.ToLowerInvariant()).Order().ToList() : [];

    /// <summary>Our plan code for a Razorpay plan id, or null.</summary>
    public string? CodeOf(string? providerPlanId) =>
        providerPlanId is null ? null : Plans.FirstOrDefault(p => p.Value == providerPlanId).Key?.ToLowerInvariant();

    private static bool Real(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith("dummy-", StringComparison.OrdinalIgnoreCase) && !value.StartsWith('<');
}
