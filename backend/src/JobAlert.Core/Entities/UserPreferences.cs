namespace JobAlert.Core.Entities;

public class UserPreferences
{
    public Guid UserId { get; set; }
    public short? ExperienceYears { get; set; }
    public string[] WorkModes { get; set; } = [];
    public string[] PreferredLocations { get; set; } = [];
    public decimal? SalaryMinLpa { get; set; }
    public decimal? SalaryMaxLpa { get; set; }
    public string[] Skills { get; set; } = [];
    public string[] ExcludedKeywords { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
