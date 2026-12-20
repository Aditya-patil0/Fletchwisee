using System.Text.RegularExpressions;

namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Finds the words a user does not want in a job title, as whole words: "intern" leaves out "Backend Intern" but not
/// "International Sales". One pattern for both sides: .NET matches it for the emails, PostgreSQL for the dashboard.
/// </summary>
public static class ExcludedWords
{
    /// <summary>The pattern, to be used ignoring case, or null when there is nothing to exclude.</summary>
    public static string? Pattern(IEnumerable<string> words)
    {
        // \w around it and not \b, which would not find the end of "C++" or "C#".
        var escaped = words.Select(w => w.Trim()).Where(w => w.Length > 0).Select(Regex.Escape).ToList();
        return escaped.Count == 0 ? null : $@"(?<!\w)(?:{string.Join('|', escaped)})(?!\w)";
    }
}
