namespace JobAlert.Core.Entities;

public class User
{
    public Guid Id { get; set; }
    /// <summary>The login key. Null only for an account made when password sign-up existed, until its owner signs in with Google.</summary>
    public string? GoogleSub { get; set; }
    /// <summary>The stable Apple account subject used for Apple Sign-In.</summary>
    public string? AppleSub { get; set; }
    public string Email { get; set; } = string.Empty;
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
