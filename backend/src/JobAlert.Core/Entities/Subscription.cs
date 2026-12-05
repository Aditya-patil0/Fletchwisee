namespace JobAlert.Core.Entities;

public class Subscription
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public short PlanId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Provider { get; set; } = "razorpay";
    public string ProviderSubscriptionId { get; set; } = string.Empty;
    public DateTimeOffset CurrentPeriodStart { get; set; }
    public DateTimeOffset CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
