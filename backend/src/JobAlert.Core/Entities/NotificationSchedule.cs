namespace JobAlert.Core.Entities;

/// <summary>One row per user per slot. This table is the notification work queue.</summary>
public class NotificationSchedule
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public string SlotType { get; set; } = string.Empty;
    public TimeOnly LocalTime { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string Status { get; set; } = "idle";
    public DateTimeOffset? NextRunAt { get; set; }
    public short Attempts { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public DateTimeOffset? LastSentAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
