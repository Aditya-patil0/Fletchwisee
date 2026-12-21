using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Search;

public sealed class BrightDataApi(JobSearchHttp http, TimeProvider clock) : IJobSearchApi
{
    public const string DefaultZone = "serp_api1";

    public string Code => JobApi.BrightData;
    public bool SearchesByCountry => false;
    public bool NeedsAppId => false;
    public bool TakesAppId => true;

    public Task<JobSearchResult> SearchAsync(JobSearch search, JobApiKeys keys, CancellationToken cancellationToken)
    {
        var google = $"https://www.google.com/search?q={Uri.EscapeDataString($"{search.Term} jobs in {search.Place}")}&ibp=htl%3Bjobs&hl=en";
        if (FoundJobs.CountriesOf(search.Place) is [var country]) google += $"&gl={country.ToLowerInvariant()}";
        var body = new
        {
            zone = string.IsNullOrEmpty(keys.AppId) ? DefaultZone : keys.AppId,
            url = google + "&brd_json=1",
            format = "raw",
        };
        return http.PostAsync("Bright Data", "https://ub.api.brightdata.com/request", body, [("Authorization", $"Bearer {keys.ApiKey}")], keys,
            search.MaxCalls, root => Read(root, search.Place), cancellationToken);
    }

    private JobSearchResult Read(JsonElement root, string place)
    {
        if (Child(root, "jobs") is not { } answer || Child(answer, "items") is not { ValueKind: JsonValueKind.Array })
            return Child(root, "general") is { ValueKind: JsonValueKind.Object }
                ? new JobSearchResult([])
                : throw new JsonException("Missing jobs");

        var searched = FoundJobs.CountriesOf(place);
        var jobs = new List<FoundJob>();
        foreach (var r in List(answer, "items"))
        {
            var location = Str(r, "location");
            var isRemote = string.Equals(location?.Trim(), "Anywhere", StringComparison.OrdinalIgnoreCase);
            var links = List(r, "postings").Select(p => Str(p, "link")).Where(IsHttpUrl).OfType<string>().ToList();
            var countries = FoundJobs.CountriesOf(location);
            var found = FoundJobs.Create(
                Str(r, "company"), Str(r, "title"), location, links.FirstOrDefault() ?? Str(r, "link"), Str(r, "description"),
                GoogleJobsApi.PostedAt(Str(r, "date"), clock.GetUtcNow()), isRemote, countries.Length > 0 ? countries : searched);
            if (found is not null) jobs.Add(found with { ApplyLinks = links });
        }
        return new JobSearchResult(jobs);
    }
}
