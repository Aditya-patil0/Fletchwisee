namespace JobAlert.Workers.Prepare;

/// <summary>Settings for the prepare worker. Bound from the "Prepare" config section.</summary>
public class PrepareOptions
{
    public const string SectionName = "Prepare";

    public int IntervalSec { get; set; } = 60;

    /// <summary>Schedule rows claimed per batch.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>A first-time user, or one idle for long, only gets jobs seen in this many hours.</summary>
    public int CutoffHours { get; set; } = 48;

    /// <summary>
    /// The most jobs in one email, also on a plan without a limit. Gmail cuts an email off at 102 KB, and the unsubscribe
    /// link is at the end. Jobs that do not fit stay new, so the next email can have them.
    /// </summary>
    public int MaxJobsPerEmail { get; set; } = 40;

    /// <summary>Attempts before a schedule row becomes failed.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Retry delays in minutes after a failed attempt.</summary>
    public int[] BackoffMinutes { get; set; } = [1, 5, 15];

    /// <summary>
    /// When a user has no new matching job, still prepare an email that says so, so the user knows the alert ran (and,
    /// for an on-demand request, that it was received). False skips the user, as before.
    /// </summary>
    public bool SendWhenNoJobs { get; set; } = true;
}
