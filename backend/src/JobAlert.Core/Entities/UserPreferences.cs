namespace JobAlert.Core.Entities;

public class UserPreferences
{
    public Guid UserId { get; set; }
    /// <summary>As the user chose it: "Fresher", "3–5 yrs" or "4.5 yrs".</summary>
    public string? Experience { get; set; }
    /// <summary>The lower end of <see cref="Experience"/>, in whole years.</summary>
    public short? ExperienceYears { get; set; }
    public string[] WorkModes { get; set; } = [];
    public string[] PreferredLocations { get; set; } = [];
    public decimal? SalaryMinLpa { get; set; }
    public decimal? SalaryMaxLpa { get; set; }
    public string[] Skills { get; set; } = [];
    public string[] DreamCompanies { get; set; } = [];
    public string? Qualification { get; set; }
    public string[] ExcludedKeywords { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
