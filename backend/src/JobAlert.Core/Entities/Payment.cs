namespace JobAlert.Core.Entities;

public class Payment
{
    public Guid Id { get; set; }
    public Guid? SubscriptionId { get; set; }

    /// <summary>Null for a payment that could not be matched to a user, which an admin looks at.</summary>
    public Guid? UserId { get; set; }
    public string ProviderPaymentId { get; set; } = string.Empty;

    /// <summary>The provider's subscription this payment belongs to, as reported by the provider.</summary>
    public string? ProviderSubscriptionId { get; set; }

    /// <summary>The email the payer gave, in lower case.</summary>
    public string? Email { get; set; }
    public int AmountPaise { get; set; }
    public string Currency { get; set; } = "INR";

    /// <summary>captured, or review for a payment that was not applied to a plan.</summary>
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>When the receipt email was claimed for sending; null until then. Set once, so a receipt goes out at most once.</summary>
    public DateTimeOffset? ReceiptSentAt { get; set; }

    /// <summary>Original webhook body, stored as jsonb.</summary>
    public string? RawPayload { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
