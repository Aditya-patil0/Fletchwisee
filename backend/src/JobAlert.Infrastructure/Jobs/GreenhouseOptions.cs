namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Settings for the Greenhouse client. "Greenhouse" config section.
/// <see cref="TimeoutSec"/>, <see cref="Retries"/> and <see cref="BackoffBaseMs"/> are read from the
/// "Fetch" section (see DependencyInjection), so the fetch settings stay in one place.
/// </summary>
public class GreenhouseOptions
{
    public const string SectionName = "Greenhouse";

    public string BaseUrl { get; set; } = "https://boards-api.greenhouse.io/v1/boards";

    public string UserAgent { get; set; } = "Fletchwisee-JobFetcher/1.0";

    /// <summary>Plain-text descriptions are cut to this many characters.</summary>
    public int DescriptionMaxChars { get; set; } = 20000;

    public int TimeoutSec { get; set; } = 20;

    public int Retries { get; set; } = 3;

    public int BackoffBaseMs { get; set; } = 500;
}
