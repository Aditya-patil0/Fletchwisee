namespace JobAlert.Core.Entities;

/// <summary>
/// A webhook the payment provider sent, kept by its id. It is claimed first, then applied, so a repeat is ignored and an
/// admin can see what happened to every event.
/// </summary>
public class WebhookEvent
{
    public string Id { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>For example payment.captured or refund.processed.</summary>
    public string? EventType { get; set; }

    /// <summary>When the provider says the event happened. Events may arrive in another order.</summary>
    public DateTimeOffset? EventCreatedAt { get; set; }

    /// <summary>The provider's payment the event is about, if any.</summary>
    public string? PaymentId { get; set; }

    /// <summary>See <see cref="WebhookEventStatus"/>.</summary>
    public string Status { get; set; } = WebhookEventStatus.Processed;

    /// <summary>How often it was tried.</summary>
    public short Attempts { get; set; }

    /// <summary>Why it failed or was ignored.</summary>
    public string? Note { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }
}

public static class WebhookEventStatus
{
    /// <summary>Claimed and being applied. One that stays here was interrupted and is applied again.</summary>
    public const string Received = "received";

    /// <summary>It changed something.</summary>
    public const string Processed = "processed";

    /// <summary>Nothing to do: an event we do not use, a repeat of a payment, or one older than what is stored.</summary>
    public const string Ignored = "ignored";

    /// <summary>It threw; Razorpay is told to send it again.</summary>
    public const string Failed = "failed";

    public static readonly string[] All = [Received, Processed, Ignored, Failed];
}
