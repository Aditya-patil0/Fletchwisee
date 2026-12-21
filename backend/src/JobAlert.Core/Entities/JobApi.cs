namespace JobAlert.Core.Entities;

/// <summary>
/// One place the fetch worker reads jobs from (the job_apis table): the Greenhouse boards of the company list, or a job
/// search API. Admins switch each one on or off, enter its keys and set how many searches a run makes. The rest is
/// written by the fetch worker.
/// </summary>
public class JobApi
{
    public const string Greenhouse = "greenhouse";
    public const string Adzuna = "adzuna";
    public const string GoogleJobs = "google_jobs";
    public const string JSearch = "jsearch";

    public string Code { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    /// <summary>Encrypted, like <see cref="ApiKeyEncrypted"/>. Only Adzuna has one.</summary>
    public string? AppIdEncrypted { get; set; }
    public string? ApiKeyEncrypted { get; set; }

    /// <summary>Searches in one fetch run. Not used for Greenhouse, which reads every active board.</summary>
    public int CallsPerRun { get; set; }

    /// <summary>Where the next run goes on in the list of searches (every search word with every place).</summary>
    public int NextPosition { get; set; }

    public DateTimeOffset? LastRunAt { get; set; }
    public string? LastStatus { get; set; }
    public string? LastError { get; set; }
    public int LastCalls { get; set; }
    public int LastJobs { get; set; }
    public int LastNewJobs { get; set; }
    public short ConsecutiveFailures { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The name people know it by.</summary>
    public static string NameOf(string code) => code switch
    {
        Greenhouse => "Greenhouse",
        Adzuna => "Adzuna",
        GoogleJobs => "Google Jobs",
        JSearch => "JSearch",
        _ => code,
    };
}
