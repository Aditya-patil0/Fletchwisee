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

    /// <summary>See <see cref="PaymentStatus"/>: captured, review (not applied to a plan), failed, partially_refunded or refunded.</summary>
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>When the receipt email was claimed for sending; null until then. Set once, so a receipt goes out at most once.</summary>
    public DateTimeOffset? ReceiptSentAt { get; set; }

    /// <summary>Razorpay's error code of a failed payment, for example BAD_REQUEST_ERROR.</summary>
    public string? FailureCode { get; set; }

    /// <summary>Why a payment failed, as Razorpay says it.</summary>
    public string? FailureReason { get; set; }

    public DateTimeOffset? FailedAt { get; set; }

    /// <summary>The time (Razorpay's clock) of the newest event applied to this payment, so an older event that arrives later changes nothing.</summary>
    public DateTimeOffset? LastEventAt { get; set; }

    /// <summary>When the failed-payment notice was claimed; null until then. Set once, so a notice is never sent twice.</summary>
    public DateTimeOffset? FailureNoticeSentAt { get; set; }

    /// <summary>Original webhook body, stored as jsonb.</summary>
    public string? RawPayload { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>The values of <see cref="Payment.Status"/>, with how far along each is. An event never moves a payment back.</summary>
public static class PaymentStatus
{
    public const string Failed = "failed";
    public const string Review = "review";
    public const string Captured = "captured";
    public const string PartiallyRefunded = "partially_refunded";
    public const string Refunded = "refunded";

    public static readonly string[] All = [Failed, Review, Captured, PartiallyRefunded, Refunded];

    /// <summary>Failed is the lowest; a captured or review payment is above it; refunds are above those.</summary>
    public static int Rank(string status) => status switch
    {
        Failed => 1,
        Review or Captured => 2,
        PartiallyRefunded => 3,
        Refunded => 4,
        _ => 0,
    };
}
