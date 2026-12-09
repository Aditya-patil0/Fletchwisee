namespace JobAlert.Workers.Fetch;

/// <summary>Settings for the fetch worker. Bound from the "Fetch" config section.</summary>
public class FetchOptions
{
    public const string SectionName = "Fetch";

    /// <summary>Slot start times in IST ("morning", "afternoon", "evening").</summary>
    public string[] SlotTimes { get; set; } = ["06:00", "12:00", "17:00"];

    /// <summary>Companies fetched in parallel.</summary>
    public int Concurrency { get; set; } = 5;

    /// <summary>Pause between request starts, in milliseconds.</summary>
    public int DelayMs { get; set; } = 150;

    public int TimeoutSec { get; set; } = 20;

    /// <summary>Retries on 429 and 5xx, with exponential backoff.</summary>
    public int Retries { get; set; } = 3;

    /// <summary>A slot is still fetched this long after its time (catch-up after a restart).</summary>
    public int MaxLatenessHours { get; set; } = 2;
}
