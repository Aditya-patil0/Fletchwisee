namespace JobAlert.Core.Entities;

/// <summary>One row per user per slot. This table is the notification work queue.</summary>
public class NotificationSchedule
{
    /// <summary>
    /// The slot of an on-demand email (Premium): one row per user, set to pending when the user asks, never planned
    /// by the fetch worker. It is not one of the user's alert times, so it is left out wherever those are counted.
    /// </summary>
    public const string OnDemand = "on_demand";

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
