using JobAlert.Infrastructure.Persistence;

namespace JobAlert.Api.Monitoring;

/// <summary>
/// The database check behind <c>/api/health</c>. That route is anonymous and exempt from the rate limit, so it must
/// not open a database connection for every request: anyone could then use up the connection pool. The answer is kept
/// for <see cref="Lifetime"/>, calls that arrive together share one check, and a check that hangs is cut off after
/// <see cref="Timeout"/> and counts as down.
/// </summary>
public sealed class DatabaseHealth
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private readonly Func<CancellationToken, Task<bool>> _probe;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _one = new(1, 1);
    private bool _healthy;
    private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;

    /// <summary>The check the app uses: can a connection to the database be made?</summary>
    public DatabaseHealth(IServiceScopeFactory scopes, TimeProvider clock)
        : this(async ct =>
        {
            using var scope = scopes.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.CanConnectAsync(ct);
        }, clock)
    {
    }

    /// <summary>For tests: any check.</summary>
    public DatabaseHealth(Func<CancellationToken, Task<bool>> probe, TimeProvider clock)
    {
        _probe = probe;
        _clock = clock;
    }

    /// <summary>True when the database answered recently. Only the caller's own cancellation is passed on.</summary>
    public async Task<bool> IsHealthyAsync(CancellationToken ct)
    {
        if (IsFresh()) return _healthy;
        await _one.WaitAsync(ct);
        try
        {
            if (IsFresh()) return _healthy; // another caller checked while this one waited
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Timeout);
            try
            {
                _healthy = await _probe(limit.Token);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                _healthy = false; // unreachable, or no answer within the timeout
            }
            _checkedAt = _clock.GetUtcNow();
            return _healthy;
        }
        finally
        {
            _one.Release();
        }
    }

    private bool IsFresh() => _clock.GetUtcNow() - _checkedAt < Lifetime;
}
