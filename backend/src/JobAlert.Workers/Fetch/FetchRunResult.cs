namespace JobAlert.Workers.Fetch;

/// <param name="Slot">The slot that ran, or null when nothing ran.</param>
/// <param name="Status">success, partial or failed; null when nothing ran.</param>
/// <param name="UsersPlanned">Schedule rows set to pending in step 9.</param>
public sealed record FetchRunResult(
    string? Slot,
    string? Status,
    int Companies,
    int CompaniesFailed,
    int JobsSeen,
    int JobsNew,
    int UsersPlanned)
{
    public static readonly FetchRunResult None = new(null, null, 0, 0, 0, 0, 0);

    public bool Ran => Slot is not null;
}
