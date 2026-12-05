namespace JobAlert.Core.Entities;

public class Plan
{
    public short Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int PriceInr { get; set; }
    public short MaxSlotsPerDay { get; set; } = 1;
    public short? MaxJobsPerEmail { get; set; }
    public bool AllowsOnDemand { get; set; }
    public bool IsActive { get; set; } = true;
}
