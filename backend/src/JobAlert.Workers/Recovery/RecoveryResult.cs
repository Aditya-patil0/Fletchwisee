namespace JobAlert.Workers.Recovery;

/// <summary>Number of rows touched by each recovery statement.</summary>
public record RecoveryResult(int Reset, int Failed, int Skipped, int OrphanRuns);
