namespace JobAlert.Core.Entities;

/// <summary>
/// A refund Razorpay reported. It is stored by the provider's payment id, not by a foreign key, because the refund
/// event can arrive before the payment's own event; <see cref="PaymentId"/> is filled in once the payment is known.
/// </summary>
public class PaymentRefund
{
    public string ProviderRefundId { get; set; } = string.Empty;
    public string ProviderPaymentId { get; set; } = string.Empty;
    public Guid? PaymentId { get; set; }
    public int AmountPaise { get; set; }
    public string Currency { get; set; } = "INR";

    /// <summary>See <see cref="RefundStatus"/>.</summary>
    public string Status { get; set; } = RefundStatus.Created;

    /// <summary>normal or optimum, as Razorpay processed it.</summary>
    public string? Speed { get; set; }

    public DateTimeOffset? EventCreatedAt { get; set; }
    public string? RawPayload { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public static class RefundStatus
{
    public const string Created = "created";
    public const string Processed = "processed";
    public const string Failed = "failed";

    public static readonly string[] All = [Created, Processed, Failed];

    /// <summary>A refund only moves from created to processed or failed.</summary>
    public static int Rank(string status) => status == Created ? 1 : 2;
}
