namespace JobAlert.Core.Entities;

/// <summary>
/// What the job search APIs are asked for. One row (id 1) that admins edit; the migration that created the table filled
/// in the <see cref="Defaults"/>.
/// </summary>
public class JobSearchSettings
{
    public const short OnlyId = 1;

    public short Id { get; set; } = OnlyId;

    /// <summary>What is typed in the search box, for example "data analyst". Which jobs are kept is up to the roles.</summary>
    public string[] SearchTerms { get; set; } = [];

    /// <summary>Two small letters, for Adzuna, which has one job list per country.</summary>
    public string[] Countries { get; set; } = [];

    /// <summary>Places for Google Jobs and JSearch, which search for "data analyst jobs in India".</summary>
    public string[] Locations { get; set; } = [];

    /// <summary>Ask only for jobs posted in this many days. Such a job counts as new when it is first found.</summary>
    public int MaxAgeDays { get; set; }

    /// <summary>Jobs in one answer of Adzuna. The other two decide this themselves.</summary>
    public int ResultsPerPage { get; set; }

    /// <summary>A job no search found again for this many days is closed, because the APIs do not say when one is filled.</summary>
    public int KeepDays { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static JobSearchSettings Defaults => new()
    {
        SearchTerms =
        [
            "software developer", "software engineer", "java developer", "full stack developer", "backend developer",
            "frontend developer", "data engineer", "data analyst", "devops engineer", "machine learning engineer",
            "ai engineer", "business analyst", "mobile developer", "qa engineer",
        ],
        Countries = ["in", "us", "gb", "ca", "au", "sg", "de", "nl"],
        Locations = ["India", "United States", "United Kingdom", "Canada", "Remote"],
        MaxAgeDays = 3,
        ResultsPerPage = 50,
        KeepDays = 14,
    };
}
