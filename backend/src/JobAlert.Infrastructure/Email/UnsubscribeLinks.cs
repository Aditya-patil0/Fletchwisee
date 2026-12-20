using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace JobAlert.Infrastructure.Email;

/// <summary>
/// The unsubscribe link in every alert email. The token is the user id with a signature, so nothing is stored and a
/// link works for as long as the signing key stays the same. It never expires: an old email must still unsubscribe.
/// </summary>
/// <remarks>
/// The signing key is derived from <c>Jwt:Key</c>, so there is no extra secret to manage. Changing <c>Jwt:Key</c> makes
/// the links in emails already sent stop working; the user can still pause alerts in the dashboard.
/// </remarks>
public sealed class UnsubscribeLinks
{
    private const int MacBytes = 16;

    private readonly string _publicUrl;
    private readonly byte[] _key;

    public UnsubscribeLinks(IConfiguration configuration)
    {
        _publicUrl = (configuration["App:PublicUrl"] ?? string.Empty).TrimEnd('/');
        // A key of its own, so an unsubscribe token can never pass as anything else signed with Jwt:Key. It keeps the
        // app's first name on purpose: with another text the links in emails already sent would stop working.
        _key = SHA256.HashData(Encoding.UTF8.GetBytes("fletchwise-unsubscribe|" + (configuration["Jwt:Key"] ?? string.Empty)));
    }

    /// <summary>True when App:PublicUrl is a web address, so links can be built. The send worker waits until it is.</summary>
    public bool IsConfigured =>
        Uri.TryCreate(_publicUrl, UriKind.Absolute, out var url) && url.Scheme is "http" or "https";

    /// <summary>The page that asks the user to confirm, for the link in the email body.</summary>
    public string PageUrl(Guid userId) => $"{_publicUrl}/unsubscribe?token={TokenFor(userId)}";

    /// <summary>The plan page of the app, where a free user upgrades. Built from App:PublicUrl like the other links.</summary>
    public string PlansUrl => $"{_publicUrl}/dashboard/plan";

    /// <summary>The jobs page of the app, with every job that matches.</summary>
    public string JobsUrl => $"{_publicUrl}/dashboard/jobs";

    /// <summary>The API address for the List-Unsubscribe header. Mail apps POST to it when the user clicks their button.</summary>
    public string OneClickUrl(Guid userId) => $"{_publicUrl}/api/unsubscribe?token={TokenFor(userId)}";

    public string TokenFor(Guid userId)
    {
        var id = userId.ToByteArray();
        return Base64Url(id.Concat(Mac(id)).ToArray());
    }

    /// <summary>The user the token was made for, or null if it is malformed or not signed by us.</summary>
    public Guid? Read(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 64) return null;
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(token.Replace('-', '+').Replace('_', '/').PadRight((token.Length + 3) / 4 * 4, '='));
        }
        catch (FormatException)
        {
            return null;
        }
        if (bytes.Length != 16 + MacBytes) return null;
        var id = bytes[..16];
        return CryptographicOperations.FixedTimeEquals(bytes[16..], Mac(id)) ? new Guid(id) : null;
    }

    private byte[] Mac(byte[] id) => HMACSHA256.HashData(_key, id)[..MacBytes];

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
