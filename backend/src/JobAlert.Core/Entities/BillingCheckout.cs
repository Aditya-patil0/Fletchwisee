namespace JobAlert.Core.Entities;

/// <summary>
/// The subscription a user last started to pay for, one row per user. A second tab gets the same one, so it cannot be
/// paid twice. Whether it was paid is asked at the provider; the paid ones are in <see cref="Subscription"/>.
/// </summary>
public class BillingCheckout
{
    public Guid UserId { get; set; }
    /// <summary>The provider's plan id. A new price is a new plan there, so an old checkout is not used for it.</summary>
    public string ProviderPlanId { get; set; } = string.Empty;
    public string ProviderSubscriptionId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
