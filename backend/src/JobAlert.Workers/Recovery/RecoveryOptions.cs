namespace JobAlert.Workers.Recovery;

/// <summary>Thresholds for startup recovery. Bound from the "Recovery" config section.</summary>
public class RecoveryOptions
{
    public const string SectionName = "Recovery";

    /// <summary>A "processing" row locked longer than this is considered stuck.</summary>
    public int StuckAfterMinutes { get; set; } = 15;

    /// <summary>A "pending" row overdue by more than this is skipped, not sent late.</summary>
    public int StaleAfterHours { get; set; } = 3;

    /// <summary>A stuck row with this many attempts or more is marked failed instead of retried.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>
    /// A stuck "sending" email with this many attempts or more is marked failed instead of retried (statement D).
    /// Keep it equal to Send:MaxAttempts.
    /// </summary>
    public int EmailMaxAttempts { get; set; } = 5;

    /// <summary>A fetch_runs row still "running" after this many hours is marked failed (statement F).</summary>
    public int OrphanRunAfterHours { get; set; } = 1;
}
