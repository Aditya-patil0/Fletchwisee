namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Guesses remote, hybrid, onsite or unknown from a job's location and title. It is a heuristic:
/// Greenhouse has no work-mode field.
/// </summary>
public static class WorkModeClassifier
{
    public static string Classify(string? location, string? title)
    {
        var text = $"{location} {title}";
        if (text.Contains("hybrid", StringComparison.OrdinalIgnoreCase)) return "hybrid";
        if (text.Contains("remote", StringComparison.OrdinalIgnoreCase)
            || text.Contains("work from home", StringComparison.OrdinalIgnoreCase)) return "remote";
        return string.IsNullOrWhiteSpace(location) ? "unknown" : "onsite";
    }
}
