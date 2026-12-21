namespace JobAlert.Core.Jobs;

/// <param name="Place">A country code for Adzuna ("in"), a place name for the others ("India").</param>
/// <param name="MaxAgeDays">Only jobs posted in this many days, as far as the API can filter on it.</param>
public sealed record JobSearch(string Term, string Place, int MaxAgeDays, int ResultsPerPage, int MaxCalls = int.MaxValue);

/// <summary>The keys of an API, not encrypted. Never log them.</summary>
public sealed record JobApiKeys(string? AppId, string ApiKey);

/// <param name="Company">As the API writes it. Empty when it does not say.</param>
public sealed record FoundJob(string Company, FetchedJob Job)
{
    public IReadOnlyList<string> ApplyLinks { get; init; } = [];
}

public sealed record JobSearchResult(IReadOnlyList<FoundJob> Jobs, JobSourceFailure? Failure = null, string? Error = null)
{
    public bool IsSuccess => Failure is null;

    public int Calls { get; init; } = 1;

    public static JobSearchResult Fail(JobSourceFailure failure, string error) => new([], failure, error);
}

/// <summary>A service that searches the jobs of many companies, unlike <see cref="IJobSource"/>, which reads one company's board.</summary>
public interface IJobSearchApi
{
    /// <summary>The code in job_apis.</summary>
    string Code { get; }

    /// <summary>Adzuna searches per country; the others take a place in the search text.</summary>
    bool SearchesByCountry { get; }

    /// <summary>True when an app id is needed as well as the key.</summary>
    bool NeedsAppId { get; }

    bool TakesAppId => NeedsAppId;

    /// <summary>One search. Never throws for problems of the provider; returns the failure instead, without any key in it.</summary>
    Task<JobSearchResult> SearchAsync(JobSearch search, JobApiKeys keys, CancellationToken cancellationToken);
}
