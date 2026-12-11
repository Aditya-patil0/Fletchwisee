namespace JobAlert.Workers;

/// <summary>Retry delays, shared by the prepare and send workers.</summary>
public static class Backoff
{
    /// <summary>
    /// Minutes to wait after the given (1-based) failed attempt. The last value repeats if the list is
    /// shorter than the number of attempts.
    /// </summary>
    public static int MinutesFor(int[] delays, int attempt) =>
        delays.Length == 0 ? 1 : delays[Math.Clamp(attempt - 1, 0, delays.Length - 1)];
}
