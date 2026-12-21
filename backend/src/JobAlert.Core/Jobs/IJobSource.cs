using JobAlert.Core.Entities;

namespace JobAlert.Core.Jobs;

/// <summary>One job as read from a company's job board or a job search API, before it is stored.</summary>
/// <param name="WorkMode">One of remote, hybrid, onsite, unknown (the jobs.work_mode CHECK values).</param>
/// <param name="RemoteCountries">Where a remote job can be done from, when the source says so. Null: read it from the location.</param>
public sealed record FetchedJob(
    string ExternalId,
    string Title,
    string? Location,
    string? Department,
    string Url,
    string? DescriptionText,
    DateTimeOffset? PostedAt,
    string WorkMode,
    string[]? RemoteCountries = null);

public enum JobSourceFailure
{
    /// <summary>The board does not exist (wrong slug). Retrying will not help.</summary>
    NotFound,

    /// <summary>The provider asked us to slow down and retries ran out.</summary>
    RateLimited,

    /// <summary>The provider answered 5xx and retries ran out.</summary>
    ServerError,

    /// <summary>No answer in time and retries ran out.</summary>
    Timeout,

    /// <summary>Connection problem and retries ran out.</summary>
    Network,

    /// <summary>The key is wrong, expired or not allowed to do this. An admin has to change it.</summary>
    KeyRefused,

    /// <summary>The answer was not what we expected (other 4xx, or not valid JSON).</summary>
    BadResponse,
}

public sealed record BoardCheck(bool Found, int JobCount, string? Error);

public sealed record JobSourceResult(IReadOnlyList<FetchedJob> Jobs, JobSourceFailure? Failure, string? Error)
{
    public IReadOnlyList<string> StillOpen { get; init; } = [];

    public bool IsWholeList { get; init; } = true;

    public bool IsSuccess => Failure is null;

    public static JobSourceResult Success(IReadOnlyList<FetchedJob> jobs) => new(jobs, null, null);

    public static JobSourceResult Fail(JobSourceFailure failure, string error) => new([], failure, error);
}

public interface IJobSource
{
    /// <summary>Reads every open job of one company. Never throws for provider problems; returns the failure instead.</summary>
    Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken);

    async Task<BoardCheck> CheckAsync(Company company, CancellationToken cancellationToken)
    {
        var result = await GetJobsAsync(company, cancellationToken);
        return new BoardCheck(result.IsSuccess, result.Jobs.Count, result.Error);
    }
}
