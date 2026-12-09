namespace JobAlert.Core.Entities;

/// <summary>
/// The send outbox (Queue 2). The prepare worker inserts "ready" rows and the send worker
/// claims them: ready -> sending -> sent | failed, with retries going back to ready.
/// </summary>
public class EmailDelivery
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public long? ScheduleId { get; set; }
    public string SlotType { get; set; } = string.Empty;
    public DateOnly LocalDate { get; set; }
    public string PlanCode { get; set; } = string.Empty;
    public short JobCount { get; set; }

    /// <summary>All matches found. The free plan shows "TotalMatches - JobCount more".</summary>
    public short TotalMatches { get; set; }

    /// <summary>ready, sending, sent, failed, bounced or complained.</summary>
    public string Status { get; set; } = "ready";

    /// <summary>Send attempts made by the send worker.</summary>
    public short Attempts { get; set; }

    /// <summary>Earliest time the send worker may claim the row. Moved forward on retry.</summary>
    public DateTimeOffset? NextAttemptAt { get; set; }

    /// <summary>Set when the send worker claims the row (status sending).</summary>
    public DateTimeOffset? LockedAt { get; set; }

    public string? ProviderMessageId { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset QueuedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}
