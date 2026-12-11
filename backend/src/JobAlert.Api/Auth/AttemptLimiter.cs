using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;

namespace JobAlert.Api.Auth;

/// <summary>
/// Limits wrong passwords for one account and emails to one address.
/// Kept in memory, so the counts start again when the app restarts and are not shared between instances.
/// </summary>
/// <remarks>
/// Wrong passwords are counted per account and client address, so someone who guesses locks out only themselves and
/// not the owner. The much higher limit per account stops guessing from many addresses at once.
/// </remarks>
public sealed class AttemptLimiter : IDisposable
{
    public const int WrongPasswordsPer15Minutes = 10;
    public const int WrongPasswordsPerAccountPer15Minutes = 100;
    public const int LinksPerHour = 3;

    private readonly PartitionedRateLimiter<string> _perClient = Create(WrongPasswordsPer15Minutes, TimeSpan.FromMinutes(15));
    private readonly PartitionedRateLimiter<string> _perAccount = Create(WrongPasswordsPerAccountPer15Minutes, TimeSpan.FromMinutes(15));
    private readonly PartitionedRateLimiter<string> _links = Create(LinksPerHour, TimeSpan.FromHours(1));

    /// <summary>Whether this client may try a password for this account. Does not count as an attempt itself.</summary>
    public bool MayTryPassword(string account, string client) =>
        _perClient.AttemptAcquire(Key(account, client), 0).IsAcquired && _perAccount.AttemptAcquire(Key(account), 0).IsAcquired;

    public void CountWrongPassword(string account, string client)
    {
        _perClient.AttemptAcquire(Key(account, client));
        _perAccount.AttemptAcquire(Key(account));
    }

    public bool AllowLink(string email) => _links.AttemptAcquire(Key(email)).IsAcquired;

    /// <summary>A hash, because the parts come from the request and can be long. Keeps every key small.</summary>
    private static string Key(params string[] parts) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));

    private static PartitionedRateLimiter<string> Create(int limit, TimeSpan window) =>
        PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetFixedWindowLimiter(
            key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window }));

    public void Dispose()
    {
        _perClient.Dispose();
        _perAccount.Dispose();
        _links.Dispose();
    }
}
