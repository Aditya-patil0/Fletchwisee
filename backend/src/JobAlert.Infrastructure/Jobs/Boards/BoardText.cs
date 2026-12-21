using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Boards;

internal static class BoardText
{
    private const int MaxId = 64;
    private const int MaxDepartment = 200;

    public static string? Title(string? title) => Cut(Clean(title)?.Trim(), MaxTitle) is { Length: > 0 } text ? text : null;

    public static string? Places(IEnumerable<string?> places)
    {
        var names = places.Select(p => Clean(p)?.Trim()).Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase);
        return Cut(string.Join("; ", names), MaxLocation) is { Length: > 0 } text ? text : null;
    }

    public static FetchedJob? Create(
        string? id, string? title, string? location, string? department, string? url, string? description,
        DateTimeOffset? postedAt, string? workplace, string? country)
    {
        id = Clean(id)?.Trim();
        title = Title(title);
        if (string.IsNullOrEmpty(id) || id.Length > MaxId || title is null || !IsHttpUrl(url)) return null;
        var mode = WorkMode(workplace, location, title);
        return new FetchedJob(
            id, title, location, Cut(Clean(department)?.Trim(), MaxDepartment), Clean(url)!, Clean(description), postedAt, mode,
            RemoteCountries(mode, location, title, country));
    }

    private static string WorkMode(string? workplace, string? location, string title)
    {
        var text = workplace?.Replace("-", "") ?? "";
        if (text.Contains("hybrid", StringComparison.OrdinalIgnoreCase)) return "hybrid";
        if (text.Contains("remote", StringComparison.OrdinalIgnoreCase)) return "remote";
        if (text.Contains("onsite", StringComparison.OrdinalIgnoreCase)) return "onsite";
        return WorkModeClassifier.Classify(location, title);
    }

    private static string[]? RemoteCountries(string mode, string? location, string title, string? country)
    {
        if (mode != "remote" || country is not { Length: 2 }) return null;
        var found = RemoteRegions.For(mode, location, title).Where(c => c != RemoteRegions.Unknown).ToArray();
        return found.Length > 0 ? found : [country.ToUpperInvariant()];
    }
}
