namespace JobAlert.Workers.Send;

/// <summary>Settings for the send worker. Bound from the "Send" config section.</summary>
public class SendOptions
{
    public const string SectionName = "Send";

    public int IntervalSec { get; set; } = 20;

    /// <summary>Outbox rows claimed per batch.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Provider rate limit, emails per second.</summary>
    public int RatePerSec { get; set; } = 10;

    /// <summary>Attempts before a delivery becomes failed.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Retry delays in minutes after a transient error.</summary>
    public int[] BackoffMinutes { get; set; } = [1, 5, 15];
}
