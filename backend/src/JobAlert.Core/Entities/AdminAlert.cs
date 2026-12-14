namespace JobAlert.Core.Entities;

/// <summary>
/// An alert already emailed to the admins, kept by a key such as <c>fetch-missed:morning:2026-12-14</c>. The unique
/// key is the claim: the monitor sends an alert only after it stored the key, so a problem is emailed once even with
/// several servers or after a restart.
/// </summary>
public class AdminAlert
{
    public long Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public DateTimeOffset SentAt { get; set; }
}
