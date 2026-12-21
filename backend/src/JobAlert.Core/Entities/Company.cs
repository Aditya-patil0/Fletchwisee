namespace JobAlert.Core.Entities;

public class Company
{
    /// <summary><see cref="AtsType"/> of a company that a job search API brought. It has no board of its own to read.</summary>
    public const string FromApi = "api";

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AtsType { get; set; } = "greenhouse";
    public string AtsSlug { get; set; } = string.Empty;
    public string? AtsHost { get; set; }
    public string? AtsSite { get; set; }
    public short CompanyTypeId { get; set; }
    public string? Website { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastFetchedAt { get; set; }
    public string? LastFetchStatus { get; set; }
    public string? LastError { get; set; }
    public short ConsecutiveFailures { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
