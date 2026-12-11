namespace JobAlert.Workers.Fetch;

/// <summary>Settings for the fetch worker. Bound from the "Fetch" config section.</summary>
/// <remarks><see cref="TimeoutSec"/>, <see cref="Retries"/> and <see cref="BackoffBaseMs"/> are also read by the Greenhouse client.</remarks>
public class FetchOptions
{
    public const string SectionName = "Fetch";

    public static readonly string[] DefaultSlotTimes = ["06:00", "12:00", "17:00"];

    /// <summary>
    /// Slot start times (morning, afternoon, evening), as HH:mm in <see cref="TimeZone"/>. Empty means
    /// <see cref="DefaultSlotTimes"/>. The property has no default value on purpose: configuration binding adds
    /// to an array that already has items, so a default here would double the list.
    /// </summary>
    public string[] SlotTimes { get; set; } = [];

    /// <summary>The time zone the slot times are in (an IANA name known to PostgreSQL).</summary>
    public string TimeZone { get; set; } = "Asia/Kolkata";

    /// <summary>Seconds between "is a slot due" checks.</summary>
    public int CheckIntervalSec { get; set; } = 60;

    /// <summary>Companies fetched in parallel.</summary>
    public int Concurrency { get; set; } = 5;

    /// <summary>Pause between request starts, in milliseconds.</summary>
    public int DelayMs { get; set; } = 150;

    public int TimeoutSec { get; set; } = 20;

    /// <summary>Retries on 429 and 5xx, with exponential backoff.</summary>
    public int Retries { get; set; } = 3;

    /// <summary>First retry waits about this long; each next one doubles it.</summary>
    public int BackoffBaseMs { get; set; } = 500;

    /// <summary>A slot is still fetched this long after its time (catch-up after a restart).</summary>
    public int MaxLatenessHours { get; set; } = 2;

    /// <summary>A failed run is retried only after this many minutes.</summary>
    public int RetryFailedRunAfterMinutes { get; set; } = 15;

    /// <summary>Failed runs allowed per slot per day, so an outage does not retry all day.</summary>
    public int MaxRunsPerSlot { get; set; } = 3;

    /// <summary>A run still "running" after this many minutes no longer blocks its slot (a crashed run).</summary>
    public int OrphanRunAfterMinutes { get; set; } = 60;

    /// <summary>
    /// A job posted longer ago than this is stored as already old (first_seen_at is its posted time), so it is not
    /// sent as a new job. This stops a new company, or its second fetch, from flooding users with its old board.
    /// </summary>
    public int FirstFetchHours { get; set; } = 24;

    /// <summary>A company with this many failed fetches in a row is flagged for admin review.</summary>
    public int FailureFlagThreshold { get; set; } = 5;

    /// <summary>Jobs written per INSERT statement.</summary>
    public int UpsertBatchSize { get; set; } = 200;
}
