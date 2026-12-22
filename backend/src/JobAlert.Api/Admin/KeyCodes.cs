using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace JobAlert.Api.Admin;

public sealed class KeyCodes(TimeProvider clock)
{
    public const int MaxTries = 5;
    public const int MaxCodesPerHour = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Pause = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();

    public (string? Code, string? Problem) Create(Guid adminId)
    {
        var entry = _entries.GetOrAdd(adminId, _ => new Entry());
        lock (entry)
        {
            var now = clock.GetUtcNow();
            entry.Created.RemoveAll(at => now - at >= TimeSpan.FromHours(1));
            if (entry.Created.Count > 0 && now - entry.Created[^1] < Pause)
                return (null, "A code was sent less than a minute ago. Check your email, or wait a minute.");
            if (entry.Created.Count >= MaxCodesPerHour)
                return (null, "Too many codes. Try again in an hour.");

            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            entry.Created.Add(now);
            entry.Hash = Hash(code);
            entry.Expires = now + Lifetime;
            entry.TriesLeft = MaxTries;
            return (code, null);
        }
    }

    public void NotSent(Guid adminId)
    {
        if (!_entries.TryGetValue(adminId, out var entry)) return;
        lock (entry)
        {
            entry.Hash = null;
            if (entry.Created.Count > 0) entry.Created.RemoveAt(entry.Created.Count - 1);
        }
    }

    public string? Use(Guid adminId, string code)
    {
        const string askAgain = "This code does not work any more. Ask for a new one.";
        if (!_entries.TryGetValue(adminId, out var entry)) return askAgain;
        lock (entry)
        {
            if (entry.Hash is null || clock.GetUtcNow() >= entry.Expires) return askAgain;
            if (CryptographicOperations.FixedTimeEquals(entry.Hash, Hash(code.Replace(" ", ""))))
            {
                entry.Hash = null;
                return null;
            }
            if (--entry.TriesLeft > 0) return "That code is not right. Check the newest email.";
            entry.Hash = null;
            return "That code is not right, and it was the last try. Ask for a new one.";
        }
    }

    private static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));

    private sealed class Entry
    {
        public List<DateTimeOffset> Created { get; } = [];
        public byte[]? Hash { get; set; }
        public DateTimeOffset Expires { get; set; }
        public int TriesLeft { get; set; }
    }
}
