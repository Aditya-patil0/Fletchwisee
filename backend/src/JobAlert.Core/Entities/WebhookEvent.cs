namespace JobAlert.Core.Entities;

/// <summary>A webhook the payment provider sent, kept by its id so that a repeat is ignored.</summary>
public class WebhookEvent
{
    public string Id { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; }
}
