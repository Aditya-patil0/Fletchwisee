using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Profile;

/// <summary>Bound from the "Encryption" config section.</summary>
public class EncryptionOptions
{
    public const string SectionName = "Encryption";
    private const int KeyBytes = 32;

    /// <summary>32 random bytes in base64. Without the same key, stored phone numbers cannot be read any more.</summary>
    public string Key { get; set; } = string.Empty;

    public bool HasUsableKey => Convert.TryFromBase64String(Key, new byte[KeyBytes + 1], out var length) && length == KeyBytes;
}

/// <summary>Encrypts phone numbers with AES-256-GCM, so a copy of the database alone does not reveal them.</summary>
public sealed class PhoneProtector(IOptions<EncryptionOptions> options, ILogger<PhoneProtector> logger)
{
    // Tells which format a stored value has, so the key or method can be changed later.
    private const string Version = "v1:";
    private static readonly int NonceSize = AesGcm.NonceByteSizes.MaxSize;
    private static readonly int TagSize = AesGcm.TagByteSizes.MaxSize;

    private readonly byte[] _key = Convert.FromBase64String(options.Value.Key);

    /// <summary>The result is tied to the user, so it cannot be copied to someone else's row.</summary>
    public string Protect(string phone, Guid userId)
    {
        var plain = Encoding.UTF8.GetBytes(phone);
        var data = new byte[NonceSize + TagSize + plain.Length]; // nonce, tag, encrypted text
        var nonce = data.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), userId.ToByteArray());
        return Version + Convert.ToBase64String(data);
    }

    /// <summary>Null if there is no phone number, or if it was stored with another key.</summary>
    public string? Read(string? stored, Guid userId)
    {
        if (stored is null) return null;
        try
        {
            var data = Convert.FromBase64String(stored[Version.Length..]).AsSpan();
            var plain = new byte[data.Length - NonceSize - TagSize];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(data[..NonceSize], data[(NonceSize + TagSize)..], data.Slice(NonceSize, TagSize), plain, userId.ToByteArray());
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException or OverflowException)
        {
            // The rest of the dashboard still works, and the user can enter the number again.
            logger.LogError(ex, "The phone number of user {UserId} cannot be read. Was Encryption__Key changed?", userId);
            return null;
        }
    }
}
