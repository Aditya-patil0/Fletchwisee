namespace JobAlert.Workers.Recovery;

/// <summary>Number of rows touched by each recovery statement.</summary>
/// <param name="Reset">Schedule rows put back to pending (A).</param>
/// <param name="Failed">Schedule rows failed (B).</param>
/// <param name="Skipped">Schedule rows skipped as overdue (C).</param>
/// <param name="OrphanRuns">Fetch runs failed (F).</param>
/// <param name="EmailsReset">Stuck "sending" emails put back to ready (D).</param>
/// <param name="EmailsFailed">Stuck "sending" emails failed, attempts used (D).</param>
/// <param name="EmailsStale">"ready" emails failed because they were too old (E).</param>
/// <param name="JobsReleased">user_job_deliveries rows deleted for the failed emails (D and E).</param>
public record RecoveryResult(
    int Reset,
    int Failed,
    int Skipped,
    int OrphanRuns,
    int EmailsReset = 0,
    int EmailsFailed = 0,
    int EmailsStale = 0,
    int JobsReleased = 0);
