namespace JobAlert.Infrastructure.Billing;

/// <summary>
/// Razorpay settings. <see cref="Plans"/> maps our plan code (pro, premium) to the monthly plan id made in the Razorpay
/// dashboard, and pro_yearly or premium_yearly to the yearly one. A plan that is not listed cannot be bought, so leaving
/// premium out hides it. A yearly plan costs <see cref="YearlyPriceMonths"/> months of the monthly price.
/// </summary>
public class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    /// <summary>A year costs this many months: two months are free.</summary>
    public const int YearlyPriceMonths = 10;

    /// <summary>Added to a plan code for its yearly plan id, as in pro_yearly.</summary>
    public const string YearlySuffix = "_yearly";

    public string KeyId { get; set; } = string.Empty;
    public string KeySecret { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public Dictionary<string, string> Plans { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the keys are real, not empty or the placeholders of .env.example.</summary>
    public bool IsConfigured => Real(KeyId) && Real(KeySecret) && Real(WebhookSecret);

    /// <summary>The plan codes that can be bought monthly now.</summary>
    public IReadOnlyList<string> AvailablePlans => Available(yearly: false);

    /// <summary>The plan codes that can also be bought for a year now.</summary>
    public IReadOnlyList<string> AvailableYearlyPlans => Available(yearly: true);

    /// <summary>Our plan code for a Razorpay plan id, monthly or yearly, or null.</summary>
    public string? CodeOf(string? providerPlanId) => BaseCode(KeyOf(providerPlanId));

    /// <summary>True when the Razorpay plan id is one of the yearly plans.</summary>
    public bool IsYearly(string? providerPlanId) => IsYearlyKey(KeyOf(providerPlanId));

    /// <summary>The Razorpay plan id for a plan code and period, or null when it cannot be bought.</summary>
    public string? PlanIdFor(string planCode, bool yearly) =>
        Plans.TryGetValue(yearly ? planCode + YearlySuffix : planCode, out var id) && Real(id) ? id : null;

    /// <summary>The plan code without the yearly suffix: pro_yearly becomes pro.</summary>
    public static string? BaseCode(string? key) =>
        key is null ? null : (IsYearlyKey(key) ? key[..^YearlySuffix.Length] : key).ToLowerInvariant();

    private static bool IsYearlyKey(string? key) => key?.EndsWith(YearlySuffix, StringComparison.OrdinalIgnoreCase) == true;

    private string? KeyOf(string? providerPlanId) =>
        providerPlanId is null ? null : Plans.FirstOrDefault(p => p.Value == providerPlanId).Key;

    private IReadOnlyList<string> Available(bool yearly) =>
        IsConfigured
            ? Plans.Where(p => Real(p.Value) && IsYearlyKey(p.Key) == yearly).Select(p => BaseCode(p.Key)!).Distinct().Order().ToList()
            : [];

    private static bool Real(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith("dummy-", StringComparison.OrdinalIgnoreCase) && !value.StartsWith('<');
}
