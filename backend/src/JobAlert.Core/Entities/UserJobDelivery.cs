namespace JobAlert.Core.Entities;

/// <summary>Which job was sent to which user. A job is never sent to the same user twice.</summary>
public class UserJobDelivery
{
    public Guid UserId { get; set; }
    public long JobId { get; set; }
    public long DeliveryId { get; set; }
    public short Position { get; set; }
}
