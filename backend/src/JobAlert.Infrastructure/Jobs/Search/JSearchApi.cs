using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Search;

/// <summary>JSearch on RapidAPI. About 10 jobs an answer, collected from many job sites.</summary>
public sealed class JSearchApi(JobSearchHttp http) : IJobSearchApi
{
    private const string Host = "jsearch.p.rapidapi.com";

    public string Code => JobApi.JSearch;
    public bool SearchesByCountry => false;
    public bool NeedsAppId => false;

    public Task<JobSearchResult> SearchAsync(JobSearch search, JobApiKeys keys, CancellationToken cancellationToken)
    {
        var posted = search.MaxAgeDays switch { <= 1 => "today", <= 3 => "3days", <= 7 => "week", _ => "month" };
        var url = $"https://{Host}/search-v2?query={Uri.EscapeDataString($"{search.Term} jobs in {search.Place}")}"
            + $"&page=1&num_pages=1&date_posted={posted}";
        if (FoundJobs.CountriesOf(search.Place) is [var country]) url += $"&country={country.ToLowerInvariant()}";
        return http.GetAsync("JSearch", url, [("X-RapidAPI-Key", keys.ApiKey), ("X-RapidAPI-Host", Host)], keys, search.MaxCalls, Read, cancellationToken);
    }

    private static JobSearchResult Read(JsonElement root)
    {
        var data = Child(root, "data") ?? default;
        var items = data.ValueKind == JsonValueKind.Array ? data : Child(data, "jobs") ?? default;
        if (items.ValueKind != JsonValueKind.Array)
            return JobSearchResult.Fail(JobSourceFailure.BadResponse, "JSearch: unexpected response shape");

        var jobs = new List<FoundJob>();
        foreach (var r in items.EnumerateArray())
        {
            var country = Str(r, "job_country");
            var place = string.Join(", ", new[] { Str(r, "job_city"), Str(r, "job_state"), country }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
            var isRemote = Child(r, "job_is_remote") is { ValueKind: JsonValueKind.True };
            var found = FoundJobs.Create(
                Str(r, "employer_name"), Str(r, "job_title"), place, Str(r, "job_apply_link"),
                Str(r, "job_description"), Date(r, "job_posted_at_datetime_utc"), isRemote,
                country is { Length: 2 } ? [country.ToUpperInvariant()] : FoundJobs.CountriesOf(place));
            var links = List(r, "apply_options").Select(o => Str(o, "apply_link")).Where(IsHttpUrl).OfType<string>().ToList();
            if (found is not null) jobs.Add(found with { ApplyLinks = links });
        }
        return new JobSearchResult(jobs);
    }
}
