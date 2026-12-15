namespace JobAlert.Core.Entities;

/// <summary>
/// One admin-set limit on what a user may enter in the profile, for example how many dream companies. A key without a
/// row uses the default in the API (<c>ProfileLimits.Defaults</c>), so the table starts empty.
/// </summary>
public class AppLimit
{
    public string Key { get; set; } = string.Empty;
    public int Value { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
