namespace JobAlert.Core.Entities;

public class Payment
{
    public Guid Id { get; set; }
    public Guid? SubscriptionId { get; set; }
    public Guid UserId { get; set; }
    public string ProviderPaymentId { get; set; } = string.Empty;
    public int AmountPaise { get; set; }
    public string Currency { get; set; } = "INR";
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>Original webhook body, stored as jsonb.</summary>
    public string? RawPayload { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
