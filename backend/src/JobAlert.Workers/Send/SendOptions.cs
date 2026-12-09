namespace JobAlert.Workers.Send;

/// <summary>Settings for the send worker. Bound from the "Send" config section.</summary>
public class SendOptions
{
    public const string SectionName = "Send";

    /// <summary>Seconds between runs. One batch per run, so the database and SMTP get a rest in between.</summary>
    public int IntervalSec { get; set; } = 150;

    /// <summary>Outbox rows claimed per batch.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Provider rate limit, emails per second.</summary>
    public int RatePerSec { get; set; } = 10;

    /// <summary>Attempts before a delivery becomes failed.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>Retry delays in minutes after a transient error. The last value repeats if the list is shorter than MaxAttempts.</summary>
    public int[] BackoffMinutes { get; set; } = [1, 5, 15, 30, 60];

    /// <summary>Emails the provider allows in 24 hours (Brevo free plan: 300). Counted over a rolling 24 hours.</summary>
    public int DailyLimit { get; set; } = 300;

    /// <summary>An email prepared more than this many hours ago is dropped instead of sent late.</summary>
    public int MaxAgeHours { get; set; } = 3;

    /// <summary>Delay in minutes before the retry that follows the given (1-based) failed attempt.</summary>
    public int BackoffMinutesFor(int attempt)
    {
        if (BackoffMinutes.Length == 0) return 1;
        return BackoffMinutes[Math.Clamp(attempt - 1, 0, BackoffMinutes.Length - 1)];
    }
}
