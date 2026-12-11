using System.Threading.RateLimiting;

namespace JobAlert.Api.Auth;

/// <summary>
/// Limits guesses against one account and emails to one address, whatever IP address they come from.
/// Kept in memory, so the counts start again when the app restarts and are not shared between instances.
/// </summary>
public sealed class AttemptLimiter : IDisposable
{
    public const int SignInsPer15Minutes = 10;
    public const int LinksPerHour = 3;

    private readonly PartitionedRateLimiter<string> _signIns = Create(SignInsPer15Minutes, TimeSpan.FromMinutes(15));
    private readonly PartitionedRateLimiter<string> _links = Create(LinksPerHour, TimeSpan.FromHours(1));

    public bool AllowPasswordCheck(string account) => _signIns.AttemptAcquire(account).IsAcquired;

    public bool AllowLink(string email) => _links.AttemptAcquire(email).IsAcquired;

    private static PartitionedRateLimiter<string> Create(int limit, TimeSpan window) =>
        PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetFixedWindowLimiter(
            key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window }));

    public void Dispose()
    {
        _signIns.Dispose();
        _links.Dispose();
    }
}
