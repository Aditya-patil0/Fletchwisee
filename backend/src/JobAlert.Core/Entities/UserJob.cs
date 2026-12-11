namespace JobAlert.Core.Entities;

/// <summary>A job the user saved or marked as applied. The row is deleted when neither is true any more.</summary>
public class UserJob
{
    public Guid UserId { get; set; }
    public long JobId { get; set; }
    public bool IsSaved { get; set; }
    /// <summary>Null when the user has not marked the job as applied.</summary>
    public DateTimeOffset? AppliedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
