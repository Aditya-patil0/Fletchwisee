namespace JobAlert.Core.Entities;

public class EmailDelivery
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public long? ScheduleId { get; set; }
    public string SlotType { get; set; } = string.Empty;
    public DateOnly LocalDate { get; set; }
    public string PlanCode { get; set; } = string.Empty;
    public short JobCount { get; set; }
    public string Status { get; set; } = "queued";
    public string? ProviderMessageId { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset QueuedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}
