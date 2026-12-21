using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Search;

/// <summary>
/// Adzuna's job search: one list per country, newest first. It gives only the start of a description. Its terms ask
/// to name "The Adzuna API" as the source, with a link, wherever its jobs are shown; the dashboard does, the emails do not.
/// </summary>
public sealed class AdzunaApi(JobSearchHttp http) : IJobSearchApi
{
    /// <summary>The countries Adzuna has a job list for.</summary>
    public static readonly string[] Countries =
        ["at", "au", "be", "br", "ca", "ch", "de", "es", "fr", "gb", "in", "it", "mx", "nl", "nz", "pl", "sg", "us", "za"];

    public string Code => JobApi.Adzuna;
    public bool SearchesByCountry => true;
    public bool NeedsAppId => true;

    public Task<JobSearchResult> SearchAsync(JobSearch search, JobApiKeys keys, CancellationToken cancellationToken)
    {
        var url = $"https://api.adzuna.com/v1/api/jobs/{Uri.EscapeDataString(search.Place)}/search/1"
            + $"?app_id={Uri.EscapeDataString(keys.AppId ?? "")}&app_key={Uri.EscapeDataString(keys.ApiKey)}"
            + $"&results_per_page={search.ResultsPerPage}&what={Uri.EscapeDataString(search.Term)}"
            + $"&max_days_old={search.MaxAgeDays}&sort_by=date&content-type=application/json";
        return http.GetAsync("Adzuna", url, [], keys, search.MaxCalls, root => Read(root, search.Place), cancellationToken);
    }

    private static JobSearchResult Read(JsonElement root, string country)
    {
        if (Child(root, "results") is not { ValueKind: JsonValueKind.Array }) throw new JsonException("Missing results");
        var jobs = new List<FoundJob>();
        foreach (var r in List(root, "results"))
        {
            var found = FoundJobs.Create(
                Child(r, "company") is { } company ? Str(company, "display_name") : null,
                Str(r, "title"),
                Child(r, "location") is { } location ? Str(location, "display_name") : null,
                Str(r, "redirect_url"), Str(r, "description"), Date(r, "created"),
                isRemote: false,
                // The list is that of one country, so a remote job in it is for people there.
                remoteCountries: [country.ToUpperInvariant()]);
            if (found is not null) jobs.Add(found);
        }
        return new JobSearchResult(jobs);
    }
}
