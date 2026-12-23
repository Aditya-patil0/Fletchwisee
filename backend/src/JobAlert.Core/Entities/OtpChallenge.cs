namespace JobAlert.Core.Entities;

/// <summary>
/// The one list of things that need an emailed code first. Each purpose is its own flag: verifying one never unlocks
/// another. To add a purpose: add it here (and to <see cref="All"/>), add a migration for the CHECK
/// <c>ck_otp_challenges_purpose</c>, require it on the server where the action happens, and pass it from the UI.
/// </summary>
public static class OtpPurposes
{
    /// <summary>Giving a user admin access.</summary>
    public const string AdminGrant = "admin_grant";

    /// <summary>Taking admin access away from a user.</summary>
    public const string AdminRemove = "admin_remove";

    /// <summary>Disabling a user.</summary>
    public const string UserDisable = "user_disable";

    /// <summary>Downloading every user's data, with mobile numbers, as a spreadsheet.</summary>
    public const string UsersExport = "users_export";

    /// <summary>Every purpose the API accepts. Keep equal to the CHECK in the migration (a test compares).</summary>
    public static readonly string[] All = [AdminGrant, AdminRemove, UserDisable, UsersExport];

    /// <summary>The purposes only an admin may ask for.</summary>
    public static bool NeedsAdmin(string purpose) => purpose is AdminGrant or AdminRemove or UserDisable or UsersExport;
}

/// <summary>
/// One emailed code. The code itself is never stored, only an HMAC of it. A purpose counts as unlocked (the flag is
/// true) for the user while some challenge of that purpose was verified less than the flag window ago.
/// </summary>
public class OtpChallenge
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public byte[] CodeHash { get; set; } = [];
    public short AttemptsLeft { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
