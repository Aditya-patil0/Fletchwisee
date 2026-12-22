namespace JobAlert.Core.Entities;

public class User
{
    public Guid Id { get; set; }
    /// <summary>The login key. Null only for an account made when password sign-up existed, until its owner signs in with Google.</summary>
    public string? GoogleSub { get; set; }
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
    /// <summary>Why the user unsubscribed, if they said: one of <see cref="LeaveReasons.All"/>.</summary>
    public string? UnsubscribeReason { get; set; }
    /// <summary>What else the user wrote when they unsubscribed.</summary>
    public string? UnsubscribeNote { get; set; }
    public DateTimeOffset? ConsentTermsAt { get; set; }
    public bool ConsentAnalytics { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>The answers to "Why are you leaving?" on the unsubscribe page.</summary>
public static class LeaveReasons
{
    public const string FoundJob = "found_job";
    public const string TooManyEmails = "too_many_emails";
    public const string JobsDoNotFit = "jobs_do_not_fit";
    public const string OtherSite = "other_site";
    public const string Other = "other";

    public static readonly string[] All = [FoundJob, TooManyEmails, JobsDoNotFit, OtherSite, Other];

    public static string Label(string? reason) => reason switch
    {
        FoundJob => "Found a job",
        TooManyEmails => "Too many emails",
        JobsDoNotFit => "The jobs do not fit",
        OtherSite => "Uses another site",
        Other => "Something else",
        _ => "",
    };
}
