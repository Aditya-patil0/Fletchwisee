using System.Security.Cryptography;
using System.Text;

namespace JobAlert.Infrastructure.Security;

/// <summary>Encrypts short texts with AES-256-GCM. Used for phone numbers and for the keys of the job search APIs.</summary>
public static class AesText
{
    public const int KeyBytes = 32;

    // Tells which format a stored value has, so the key or method can be changed later.
    private const string Version = "v1:";
    private static readonly int NonceSize = AesGcm.NonceByteSizes.MaxSize;
    private static readonly int TagSize = AesGcm.TagByteSizes.MaxSize;

    /// <param name="owner">What the value belongs to. It can only be read with the same owner, so it cannot be copied to another row.</param>
    public static string Protect(byte[] key, string text, byte[] owner)
    {
        var plain = Encoding.UTF8.GetBytes(text);
        var data = new byte[NonceSize + TagSize + plain.Length]; // nonce, tag, encrypted text
        var nonce = data.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), owner);
        return Version + Convert.ToBase64String(data);
    }

    /// <summary>False when it was stored with another key or for another owner, or is damaged.</summary>
    public static bool TryRead(byte[] key, string stored, byte[] owner, out string text, out Exception? problem)
    {
        try
        {
            var data = Convert.FromBase64String(stored[Version.Length..]).AsSpan();
            var plain = new byte[data.Length - NonceSize - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(data[..NonceSize], data[(NonceSize + TagSize)..], data.Slice(NonceSize, TagSize), plain, owner);
            (text, problem) = (Encoding.UTF8.GetString(plain), null);
            return true;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException or OverflowException)
        {
            (text, problem) = ("", ex);
            return false;
        }
    }
}
