using System.Security.Cryptography;
using System.Text;

namespace JobAlert.Workers.Send;

/// <summary>
/// Builds the Message-ID of a delivery: SHA-256 of its identity, so every retry of the same
/// delivery carries the same id, and the bounce webhook can find the row by it.
/// </summary>
public static class MessageIdFactory
{
    /// <returns>"hash@domain", without angle brackets.</returns>
    public static string Create(long deliveryId, Guid userId, string slotType, DateOnly localDate, string domain)
    {
        var identity = $"{deliveryId}|{userId:D}|{slotType}|{localDate:yyyy-MM-dd}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant();
        return $"{hash}@{domain}";
    }
}
