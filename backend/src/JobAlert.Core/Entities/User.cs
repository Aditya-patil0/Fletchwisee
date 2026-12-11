namespace JobAlert.Core.Entities;

public class User
{
    public Guid Id { get; set; }
    /// <summary>Null for a user who signed up with a password and never used Google.</summary>
    public string? GoogleSub { get; set; }
    public string Email { get; set; } = string.Empty;
    /// <summary>In lower case. An optional second way, besides the email, to sign in with a password.</summary>
    public string? Username { get; set; }
    /// <summary>Null for a user who only signs in with Google.</summary>
    public string? PasswordHash { get; set; }
    /// <summary>Sessions that started before this moment are no longer valid.</summary>
    public DateTimeOffset? PasswordChangedAt { get; set; }
    public string? FullName { get; set; }
    public string? AvatarUrl { get; set; }
    public string? PhoneEncrypted { get; set; }
    /// <summary>Two-letter country of the phone number. Some countries share a dialling code.</summary>
    public string? PhoneCountry { get; set; }
    public bool PhoneOnWhatsApp { get; set; }
    /// <summary>Where the user lives. Null until the first onboarding step is saved.</summary>
    public string? City { get; set; }
    public string? LinkedinUrl { get; set; }
    /// <summary>A small picture the user chose, as a data URL.</summary>
    public string? Photo { get; set; }
    public string? DateOfBirthEncrypted { get; set; }
    public string Timezone { get; set; } = "Asia/Kolkata";
    public string Role { get; set; } = "user";
    public short PlanId { get; set; } = 1;
    public bool OnboardingCompleted { get; set; }
    public bool AlertsEnabled { get; set; } = true;
    public DateTimeOffset? UnsubscribedAt { get; set; }
    public DateTimeOffset? ConsentTermsAt { get; set; }
    public bool ConsentAnalytics { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
