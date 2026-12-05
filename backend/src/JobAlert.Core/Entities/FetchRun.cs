namespace JobAlert.Core.Entities;

public class FetchRun
{
    public long Id { get; set; }
    public string SlotType { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Status { get; set; } = "running";
    public int CompaniesTotal { get; set; }
    public int CompaniesFailed { get; set; }
    public int JobsSeen { get; set; }
    public int JobsNew { get; set; }
    public string? ErrorSummary { get; set; }
}
