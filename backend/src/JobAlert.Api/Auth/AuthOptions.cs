using System.Text;
using JobAlert.Core.Entities;

namespace JobAlert.Api.Auth;

/// <summary>Settings for our own session token. Bound from the "Jwt" config section.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";
    private const int MinKeyBytes = 32;

    /// <summary>Secret that signs sessions. Anyone who knows it can sign in as any user.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>How long a session lasts before the user must sign in again.</summary>
    public int LifetimeDays { get; set; } = 7;

    /// <summary>False for a short key, and for the placeholders in the repo, which are public.</summary>
    public bool HasUsableKey =>
        Encoding.UTF8.GetByteCount(Key) >= MinKeyBytes
        && !Key.StartsWith('<')
        && !Key.Contains("change-me", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Bound from the "Google" config section.</summary>
public class GoogleOptions
{
    public const string SectionName = "Google";

    /// <summary>OAuth client id. Only tokens issued for this client are accepted.</summary>
    public string ClientId { get; set; } = string.Empty;

    public bool IsConfigured =>
        ClientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
        && !ClientId.StartsWith("dummy-", StringComparison.Ordinal);
}

/// <summary>Bound from the "Apple" config section.</summary>
public class AppleOptions
{
    public const string SectionName = "Apple";

    public string ClientId { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId)
        && !ClientId.StartsWith('<')
        && !ClientId.StartsWith("dummy-", StringComparison.Ordinal);
}

/// <summary>Bound from the "Admin" config section.</summary>
public class AdminOptions
{
    public const string SectionName = "Admin";

    /// <summary>
    /// Comma-separated emails that become admin when they sign in. This is how the first admin is made.
    /// Removing an email here does not remove the role from the user.
    /// </summary>
    public string Emails { get; set; } = string.Empty;

    public bool Includes(string email) =>
        Emails.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains(email, StringComparer.OrdinalIgnoreCase);

    /// <summary>Makes the user an admin if their email is listed. Call it only once the email is verified.</summary>
    public void GrantRole(User user, ILogger logger)
    {
        if (user.Role == "admin" || !Includes(user.Email)) return;
        user.Role = "admin";
        logger.LogWarning("User {UserId} is now an admin, from Admin:Emails", user.Id);
    }
}
