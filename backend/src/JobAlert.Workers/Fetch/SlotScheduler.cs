namespace JobAlert.Workers.Fetch;

/// <summary>A fetch_runs row of today, reduced to what the scheduler needs.</summary>
public sealed record SlotRunInfo(string SlotType, string Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt);

/// <summary>
/// Decides which slot, if any, should be fetched now. Pure, so it is tested without a database.
/// </summary>
public static class SlotScheduler
{
    public static readonly string[] SlotTypes = ["morning", "afternoon", "evening"];

    /// <param name="nowLocal">The time of day in <see cref="FetchOptions.TimeZone"/>.</param>
    /// <param name="now">The current instant (from the database clock).</param>
    /// <param name="todaysRuns">fetch_runs rows that started today in the slot time zone.</param>
    /// <returns>The earliest slot that is due, or null.</returns>
    public static string? FindDueSlot(TimeOnly nowLocal, DateTimeOffset now, FetchOptions options, IReadOnlyList<SlotRunInfo> todaysRuns)
    {
        var times = ParseSlotTimes(options);
        var lateness = TimeSpan.FromHours(options.MaxLatenessHours);

        for (var i = 0; i < times.Length; i++)
        {
            var start = times[i].ToTimeSpan();
            var current = nowLocal.ToTimeSpan();
            if (current < start || current > start + lateness) continue;

            if (IsBlocked(SlotTypes[i], now, options, todaysRuns)) continue;
            return SlotTypes[i];
        }

        return null;
    }

    /// <summary>The slot times in order, one for each of morning, afternoon, evening.</summary>
    public static TimeOnly[] ParseSlotTimes(FetchOptions options)
    {
        var configured = options.SlotTimes.Length == 0 ? FetchOptions.DefaultSlotTimes : options.SlotTimes;
        if (configured.Length != SlotTypes.Length)
            throw new InvalidOperationException(
                $"Fetch:SlotTimes needs {SlotTypes.Length} times (morning, afternoon, evening), found {configured.Length}");

        return configured
            .Select(s => TimeOnly.TryParseExact(s, "HH:mm", out var t)
                ? t
                : throw new InvalidOperationException($"Fetch:SlotTimes has '{s}'; use HH:mm"))
            .ToArray();
    }

    private static bool IsBlocked(string slot, DateTimeOffset now, FetchOptions options, IReadOnlyList<SlotRunInfo> runs)
    {
        var mine = runs.Where(r => r.SlotType == slot).ToList();

        if (mine.Any(r => r.Status is "success" or "partial")) return true;

        // A run that is still going blocks the slot, unless it has been "running" so long that it crashed.
        var orphanLimit = now - TimeSpan.FromMinutes(options.OrphanRunAfterMinutes);
        if (mine.Any(r => r.Status == "running" && r.StartedAt > orphanLimit)) return true;

        var failed = mine.Where(r => r.Status == "failed").ToList();
        if (failed.Count >= options.MaxRunsPerSlot) return true;

        var lastFailure = failed.Count == 0 ? (DateTimeOffset?)null : failed.Max(r => r.FinishedAt ?? r.StartedAt);
        return lastFailure is { } at && now - at < TimeSpan.FromMinutes(options.RetryFailedRunAfterMinutes);
    }
}
