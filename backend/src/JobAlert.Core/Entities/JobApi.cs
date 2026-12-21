namespace JobAlert.Core.Entities;

/// <summary>
/// One place the fetch worker reads jobs from (the job_apis table): one kind of job board of the company list, or a job
/// search API. Admins switch each one on or off, enter its keys and set how many searches a run makes. The rest is
/// written by the fetch worker.
/// </summary>
public class JobApi
{
    public const string Greenhouse = "greenhouse";
    public const string Adzuna = "adzuna";
    public const string GoogleJobs = "google_jobs";
    public const string JSearch = "jsearch";
    public const string BrightData = "bright_data";
    public const string Lever = "lever";
    public const string Ashby = "ashby";
    public const string SmartRecruiters = "smartrecruiters";
    public const string Workday = "workday";

    public static readonly string[] Boards = [Greenhouse, Lever, Ashby, SmartRecruiters, Workday];

    public static readonly IReadOnlyDictionary<string, (int CallsPerRun, int MonthlyLimit)> Defaults =
        new Dictionary<string, (int CallsPerRun, int MonthlyLimit)>
        {
            [Adzuna] = (25, 2500),
            [GoogleJobs] = (2, 250),
            [JSearch] = (1, 100),
            [BrightData] = (55, 5000),
        };

    public string Code { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    /// <summary>Encrypted, like <see cref="ApiKeyEncrypted"/>. Adzuna's app id, or the zone of Bright Data.</summary>
    public string? AppIdEncrypted { get; set; }
    public string? ApiKeyEncrypted { get; set; }

    /// <summary>Searches in one fetch run. Not used for the job boards, which are all read.</summary>
    public int CallsPerRun { get; set; }

    public int? MonthlyLimit { get; set; }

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
        BrightData => "Bright Data",
        Lever => "Lever",
        Ashby => "Ashby",
        SmartRecruiters => "SmartRecruiters",
        Workday => "Workday",
        _ => code,
    };
}
