using System.Collections.Concurrent;

namespace JobAlert.Infrastructure.Monitoring;

/// <summary>One API request that ended in a server error (status 500 or above).</summary>
public sealed record ApiError(DateTimeOffset At, string Method, string Path, int Status, string? Error);

/// <summary>
/// The API's recent server errors, kept in memory for the health monitor. The API records them; the monitor reads
/// them to alert the admins and to count them in the daily report.
/// </summary>
/// <remarks>
/// Per server and lost on restart: the monitor runs in the same process as the API, so it sees that server's
/// errors. Keeps at most <see cref="Capacity"/> errors from the last day.
/// </remarks>
public sealed class ApiErrorLog(TimeProvider clock)
{
    public const int Capacity = 1000;
    private readonly ConcurrentQueue<ApiError> _errors = new();

    public void Record(string method, string path, int status, string? error)
    {
        _errors.Enqueue(new ApiError(clock.GetUtcNow(), method, path, status, error));
        var dayAgo = clock.GetUtcNow().AddDays(-1);
        while (_errors.Count > Capacity || (_errors.TryPeek(out var oldest) && oldest.At < dayAgo))
            if (!_errors.TryDequeue(out _)) break;
    }

    /// <summary>The errors recorded at or after <paramref name="since"/>, oldest first.</summary>
    public IReadOnlyList<ApiError> Since(DateTimeOffset since) => _errors.Where(e => e.At >= since).ToList();
}
