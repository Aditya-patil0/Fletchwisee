using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Search;

/// <summary>Google Jobs, through SerpApi. About 10 jobs an answer, with the full description and the link to apply.</summary>
public sealed partial class GoogleJobsApi(JobSearchHttp http, TimeProvider clock) : IJobSearchApi
{
    public string Code => JobApi.GoogleJobs;
    public bool SearchesByCountry => false;
    public bool NeedsAppId => false;

    public Task<JobSearchResult> SearchAsync(JobSearch search, JobApiKeys keys, CancellationToken cancellationToken)
    {
        var url = $"https://serpapi.com/search.json?engine=google_jobs&q={Uri.EscapeDataString($"{search.Term} jobs in {search.Place}")}"
            + $"&hl=en&api_key={Uri.EscapeDataString(keys.ApiKey)}";
        return http.GetAsync("Google Jobs (SerpApi)", url, [], keys, search.MaxCalls, root => Read(root, search.Place), cancellationToken);
    }

    private JobSearchResult Read(JsonElement root, string place)
    {
        if (Child(root, "jobs_results") is not { ValueKind: JsonValueKind.Array })
        {
            // A search without a result is an "error" here, but not one for us.
            var error = Str(root, "error");
            if (error is not null && !error.Contains("any results", StringComparison.OrdinalIgnoreCase))
                return JobSearchResult.Fail(JobSourceFailure.BadResponse, $"Google Jobs (SerpApi): {error}");
            return new JobSearchResult([]);
        }

        var searched = FoundJobs.CountriesOf(place);
        var jobs = new List<FoundJob>();
        foreach (var r in List(root, "jobs_results"))
        {
            var location = Str(r, "location");
            var extensions = Child(r, "detected_extensions") ?? default;
            var isRemote = Child(extensions, "work_from_home") is { ValueKind: JsonValueKind.True }
                || string.Equals(location?.Trim(), "Anywhere", StringComparison.OrdinalIgnoreCase);
            var links = List(r, "apply_options").Select(o => Str(o, "link")).Where(IsHttpUrl).OfType<string>().ToList();
            var link = links.FirstOrDefault() ?? Str(r, "share_link");
            var countries = FoundJobs.CountriesOf(location);
            var found = FoundJobs.Create(
                Str(r, "company_name"), Str(r, "title"), location, link, Str(r, "description"),
                PostedAt(Str(extensions, "posted_at"), clock.GetUtcNow()), isRemote,
                // "Anywhere" in a search for India is anywhere in India.
                countries.Length > 0 ? countries : searched);
            if (found is not null) jobs.Add(found with { ApplyLinks = links });
        }
        return new JobSearchResult(jobs);
    }

    /// <summary>Google only says "3 days ago". Null when it says nothing we know.</summary>
    public static DateTimeOffset? PostedAt(string? text, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.ToLowerInvariant();
        if (text.Contains("just") || text.Contains("today")) return now;
        if (text.Contains("yesterday")) return now.AddDays(-1);
        var match = Age().Match(text);
        if (!match.Success) return null;
        var count = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        return match.Groups[2].Value switch
        {
            "minute" => now.AddMinutes(-count),
            "hour" => now.AddHours(-count),
            "day" => now.AddDays(-count),
            "week" => now.AddDays(-7 * count),
            _ => now.AddDays(-30 * count),
        };
    }

    [GeneratedRegex(@"(\d{1,3})\+?\s*(minute|hour|day|week|month)")]
    private static partial Regex Age();
}
