namespace JobAlert.Core.Entities;

public class JobApiCalls
{
    public string Code { get; set; } = string.Empty;
    public DateOnly Month { get; set; }
    public int Calls { get; set; }
}
