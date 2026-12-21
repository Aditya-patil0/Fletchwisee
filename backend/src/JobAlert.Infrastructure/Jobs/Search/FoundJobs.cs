using System.Security.Cryptography;
using System.Text;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Search;

/// <summary>
/// Turns one search result into a job, the same way for every API. The APIs give one job different ids, so its id here
/// is made from the title and the city: the same opening found by two APIs is stored once (a job is unique by company
/// and id).
/// </summary>
public static class FoundJobs
{
    private const int MaxDescription = 20_000;

    /// <summary>Parts of a company name that say nothing about which company it is.</summary>
    private static readonly HashSet<string> LegalForms = new(StringComparer.Ordinal)
    {
        "inc", "incorporated", "llc", "llp", "ltd", "limited", "pvt", "private", "corp", "corporation", "gmbh", "plc", "pte", "pty", "bv", "ag",
    };

    /// <summary>Null when it has no title or no web address to apply at.</summary>
    /// <param name="remoteCountries">Used only when the job is remote.</param>
    public static FoundJob? Create(
        string? company, string? title, string? location, string? url, string? description,
        DateTimeOffset? postedAt, bool isRemote, string[] remoteCountries)
    {
        title = Clean(HtmlText.ToPlainText(title, MaxTitle))?.ReplaceLineEndings(" ").Trim();
        if (string.IsNullOrEmpty(title) || !IsHttpUrl(url)) return null;
        location = Clean(location)?.Trim();
        if (location is "") location = null;

        var mode = WorkModeClassifier.Classify(location, title);
        if (isRemote && mode != "hybrid") mode = "remote";
        return new FoundJob(Clean(company)?.Trim() ?? "", new FetchedJob(
            IdOf(title, location, mode), title, Cut(location, MaxLocation), null, Clean(url)!,
            Clean(HtmlText.ToPlainText(description, MaxDescription)), postedAt, mode,
            mode == "remote" ? remoteCountries : null));
    }

    /// <summary>The countries a place name means. Empty when it names none we know, or "Remote".</summary>
    public static string[] CountriesOf(string? place) =>
        RemoteRegions.For("remote", place, null).Where(c => c != RemoteRegions.Unknown).ToArray();

    /// <summary>The company name to compare by: "Acme Technologies Pvt. Ltd." and "ACME Technologies" are the same.</summary>
    public static string CompanyKey(string name)
    {
        var words = Words(name);
        var end = words.Count;
        while (end > 1 && LegalForms.Contains(words[end - 1])) end--;
        return string.Join(' ', words.Take(end));
    }

    private static string IdOf(string title, string? location, string mode)
    {
        var city = (location ?? "").Split(',', '|', '(')[0].Trim();
        // One name for "Bangalore" and "Bengaluru".
        city = PlaceNames.For([city]).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? (mode == "remote" ? "remote" : "");
        var text = $"{string.Join(' ', Words(title))}|{string.Join(' ', Words(city))}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32].ToLowerInvariant();
    }

    /// <summary>The words in small letters. "C++" and "C#" keep their signs, because they are other jobs than "C".</summary>
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in text.ToLowerInvariant().Append(' '))
        {
            if (char.IsLetterOrDigit(c) || c is '+' or '#') word.Append(c);
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        return words;
    }
}
