namespace JobAlert.Infrastructure.Jobs.Search;

/// <summary>
/// Technical settings of the job search APIs ("JobApis" config section). What is searched, the keys and the number of
/// searches are not here: admins change those in the app (job_apis and job_search_settings).
/// </summary>
public class JobApiOptions
{
    public const string SectionName = "JobApis";

    /// <summary>Google Jobs and JSearch read other sites while they answer, so they are slower than a job board.</summary>
    public int TimeoutSec { get; set; } = 60;

    /// <summary>Tries after the first one, on 429, 5xx, a timeout or a connection problem.</summary>
    public int Retries { get; set; } = 2;

    /// <summary>The first retry waits this long; each next one doubles it.</summary>
    public int BackoffBaseMs { get; set; } = 3000;

    /// <summary>Pause between two searches of one API.</summary>
    public int DelayMs { get; set; } = 2600;

    /// <summary>The run leaves an API alone after this many failed searches in a row.</summary>
    public int StopAfterFailures { get; set; } = 3;

    /// <summary>Admins get an email when an API failed in this many runs in a row.</summary>
    public int AlertAfterRuns { get; set; } = 3;
}
