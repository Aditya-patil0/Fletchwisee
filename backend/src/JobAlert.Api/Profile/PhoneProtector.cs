using JobAlert.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Profile;

/// <summary>Bound from the "Encryption" config section.</summary>
public class EncryptionOptions
{
    public const string SectionName = "Encryption";
    private const int KeyBytes = AesText.KeyBytes;

    /// <summary>32 random bytes in base64. Without the same key, stored phone numbers and job API keys cannot be read any more.</summary>
    public string Key { get; set; } = string.Empty;

    public bool HasUsableKey => Convert.TryFromBase64String(Key, new byte[KeyBytes + 1], out var length) && length == KeyBytes;
}

/// <summary>Encrypts phone numbers with AES-256-GCM, so a copy of the database alone does not reveal them.</summary>
public sealed class PhoneProtector(IOptions<EncryptionOptions> options, ILogger<PhoneProtector> logger)
{
    private readonly byte[] _key = Convert.FromBase64String(options.Value.Key);

    /// <summary>The result is tied to the user, so it cannot be copied to someone else's row.</summary>
    public string Protect(string phone, Guid userId) => AesText.Protect(_key, phone, userId.ToByteArray());

    /// <summary>Null if there is no phone number, or if it was stored with another key.</summary>
    public string? Read(string? stored, Guid userId)
    {
        if (stored is null) return null;
        if (AesText.TryRead(_key, stored, userId.ToByteArray(), out var phone, out var problem)) return phone;
        // The rest of the dashboard still works, and the user can enter the number again.
        logger.LogError(problem, "The phone number of user {UserId} cannot be read. Was Encryption__Key changed?", userId);
        return null;
    }
}
