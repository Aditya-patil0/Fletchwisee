namespace JobAlert.Workers.Housekeeping;

/// <summary>
/// How long old rows are kept before <see cref="DataCleanup"/> deletes them. Bound from the "Cleanup" config section.
/// A value of 0 or less keeps that table's rows forever. Payments, users and plans are never deleted here.
/// </summary>
public class CleanupOptions
{
    public const string SectionName = "Cleanup";

    /// <summary>Hours between runs. The deletes are cheap once the backlog is gone, so once a day is enough.</summary>
    public int IntervalHours { get; set; } = 24;

    /// <summary>Rows deleted per statement, so no delete holds its locks for long.</summary>
    public int BatchSize { get; set; } = 2000;

    /// <summary>Days a closed job stays after it left the company's board. Jobs a user saved or applied to stay.</summary>
    public int ClosedJobDays { get; set; } = 30;

    /// <summary>Days a finished email (sent, failed, bounced, complained) stays, with its list of jobs.</summary>
    public int EmailDays { get; set; } = 180;

    /// <summary>Days a fetch run stays. Insights and health read at most the last 30.</summary>
    public int FetchRunDays { get; set; } = 90;

    /// <summary>Days an admin change stays in the activity log.</summary>
    public int AuditDays { get; set; } = 365;

    /// <summary>Days a webhook event stays, with what became of it. Razorpay and Brevo stop retrying a webhook long before this; the time is for looking back at a payment.</summary>
    public int WebhookEventDays { get; set; } = 90;

    /// <summary>Days the record of an admin alert stays. Only today's are needed, to avoid sending one twice.</summary>
    public int AdminAlertDays { get; set; } = 90;

    /// <summary>
    /// Hours a confirmation code row stays after it expired. Only rows whose unlocked window is over are deleted. Checks
    /// always look at the expiry, so this is housekeeping only.
    /// </summary>
    public int OtpHours { get; set; } = 24;

    /// <summary>The unlocked window of a verified code, in minutes. Keep equal to <c>Otp:FlagMinutes</c>.</summary>
    public int OtpFlagMinutes { get; set; } = 15;
}
