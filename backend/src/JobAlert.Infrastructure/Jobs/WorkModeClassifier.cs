namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Guesses remote, hybrid, onsite or unknown from a job's location and title. It is a heuristic:
/// Greenhouse has no work-mode field. Unknown means that neither says it, which is most jobs.
/// </summary>
public static class WorkModeClassifier
{
    private const string Unknown = "unknown";

    private static readonly string[] OnsiteWords = ["onsite", "on-site", "on site", "in-office", "in office"];

    public static string Classify(string? location, string? title)
    {
        var text = $"{location} {title}";
        if (text.Contains("hybrid", StringComparison.OrdinalIgnoreCase)) return "hybrid";
        if (text.Contains("remote", StringComparison.OrdinalIgnoreCase)
            || text.Contains("work from home", StringComparison.OrdinalIgnoreCase)) return "remote";
        return OnsiteWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)) ? "onsite" : Unknown;
    }

    public static string[] ModesFor(string[] chosen) =>
        chosen.Contains("hybrid") || chosen.Contains("onsite") ? [.. chosen, Unknown] : chosen;
}
