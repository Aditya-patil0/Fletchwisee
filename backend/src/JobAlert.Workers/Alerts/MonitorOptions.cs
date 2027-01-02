namespace JobAlert.Workers.Alerts;

/// <summary>Settings for the health monitor (W7). Bound from the "Monitor" config section.</summary>
public class MonitorOptions
{
    public const string SectionName = "Monitor";

    /// <summary>Minutes between checks.</summary>
    public int IntervalMinutes { get; set; } = 5;

    /// <summary>Minutes after a slot's time before a fetch that has not started counts as missed.</summary>
    public int GraceMinutes { get; set; } = 30;

    /// <summary>Minutes a fetch run may stay "running" before it counts as stuck.</summary>
    public int FetchStuckMinutes { get; set; } = 60;

    /// <summary>Minutes an alert may wait to be prepared, or a prepared email to be sent, before it counts as late.</summary>
    public int BacklogMinutes { get; set; } = 30;

    /// <summary>Failed, bounced or complained emails in the last hour that raise an alert.</summary>
    public int FailedEmailThreshold { get; set; } = 10;

    /// <summary>API server errors within <see cref="ApiErrorWindowMinutes"/> that raise an alert.</summary>
    public int ApiErrorThreshold { get; set; } = 5;

    /// <summary>Failed payments in the last hour that raise an alert. A failed payment nobody can be found for is always reported.</summary>
    public int FailedPaymentThreshold { get; set; } = 5;

    public int ApiErrorWindowMinutes { get; set; } = 15;

    /// <summary>Local time (Fetch:TimeZone) of the daily report, HH:mm. After the evening slot, so the day is complete.</summary>
    public string DailyReportTime { get; set; } = "21:00";
}
