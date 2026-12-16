using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;

namespace JobAlert.Api.Profile;

/// <summary>Parts that are left out stay as they are.</summary>
/// <param name="AlertSlots">morning, afternoon, evening. Choosing them is the last onboarding step and completes it.</param>
public partial record SaveDetailsRequest(
    ProfileDetails? Profile, PreferenceDetails? Preferences, SkillDetails? Skills, string[]? AlertSlots) : IValidatableObject
{
    private const int MaxPhotoLength = 60_000;
    private const int MinCompanyTypes = 2;
    private const decimal MaxExperienceYears = 50;
    private static readonly string[] WorkModes = ["remote", "hybrid", "onsite"];
    private static readonly string[] Slots = ["morning", "afternoon", "evening"];

    /// <summary>
    /// The shape of the answers, and the widest list the API accepts at all (<see cref="ProfileLimits.Ceilings"/>). The
    /// limits the admins can change are checked in <c>ProfileWriter</c>, which reads them from the database.
    /// </summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Profile is { } p)
        {
            if (!IsText(p.FullName, 200)) yield return Invalid("profile.fullName");
            if (p.Phone is not null && !Phone().IsMatch(p.Phone)) yield return Invalid("profile.phone");
            if (p.PhoneCountry is null || !Country().IsMatch(p.PhoneCountry)) yield return Invalid("profile.phoneCountry");
            if (!IsText(p.City, 120)) yield return Invalid("profile.city");
            if (!IsLinkedin(p.LinkedinUrl)) yield return Invalid("profile.linkedinUrl");
            if (p.Photo is not null && (p.Photo.Length > MaxPhotoLength || !Photo().IsMatch(p.Photo)))
                yield return Invalid("profile.photo");
        }

        if (Preferences is { } j)
        {
            if (!IsText(j.PrimaryRole, 100)) yield return Invalid("preferences.primaryRole");
            if (!IsList(j.WorkModes, 1, 3, 10) || j.WorkModes.Except(WorkModes).Any()) yield return Invalid("preferences.workModes");
            else if (!IsList(j.Locations, j.WorkModes.All(m => m == "remote") ? 0 : 1, ProfileLimits.Ceilings.LocationsMax, 120))
                yield return Invalid("preferences.locations");
        }

        if (Skills is { } s)
        {
            if (!IsList(s.Skills, ProfileLimits.Floors.SkillsMin, ProfileLimits.Ceilings.SkillsMax, 50)) yield return Invalid("skills.skills");
            if (!IsExperience(s.Experience)) yield return Invalid("skills.experience");
            if (!IsList(s.CompanyTypes, MinCompanyTypes, 10, 20) || s.CompanyTypes.Distinct().Count() < MinCompanyTypes)
                yield return Invalid("skills.companyTypes");
            if (!IsList(s.DreamCompanies, 0, ProfileLimits.Ceilings.DreamCompaniesMax, 100)) yield return Invalid("skills.dreamCompanies");
            if (!IsText(s.Qualification, 100)) yield return Invalid("skills.qualification");
        }

        if (AlertSlots is not null && (!IsList(AlertSlots, 1, 3, 10) || AlertSlots.Except(Slots).Any()))
            yield return Invalid("alertSlots");
    }

    private static ValidationResult Invalid(string field) => new("The value is not valid.", [field]);

    private static bool IsText(string? value, int maxLength) => !string.IsNullOrWhiteSpace(value) && value.Length <= maxLength;

    private static bool IsList(string[]? values, int min, int max, int maxLength) =>
        values is not null && values.Length >= min && values.Length <= max && values.All(v => IsText(v, maxLength));

    /// <summary>Empty, a LinkedIn address, or only the name at its end. Nothing else, because it may be shown as a link.</summary>
    private static bool IsLinkedin(string? value) =>
        string.IsNullOrWhiteSpace(value) || (value.Length <= 300 && Linkedin().IsMatch(value.Trim()));

    /// <summary>"Fresher", years such as "4.5 yrs", or a range such as "3–5 yrs", up to 50 years.</summary>
    private static bool IsExperience(string? value) =>
        IsText(value, 20) && (value == "Fresher" || (Years().Match(value!) is { Success: true } match
            && match.Groups["years"].Captures.All(c => decimal.Parse(c.Value, CultureInfo.InvariantCulture) <= MaxExperienceYears)));

    // With the country code, a phone number has at most 15 digits (E.164).
    [GeneratedRegex(@"^\+[0-9]{7,15}\z")]
    private static partial Regex Phone();

    // The profile form has the same rule (PersonalDetailsCard).
    [GeneratedRegex(@"^(?:(?:https?://)?(?:[a-z0-9-]+\.)*linkedin\.com(?:/[^\s<>""']*)?|[a-z0-9-]+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Linkedin();

    [GeneratedRegex(@"^(?<years>[0-9]{1,3}(?:\.[0-9])?)(?:[–-](?<years>[0-9]{1,3}))? yrs?\z")]
    private static partial Regex Years();

    [GeneratedRegex(@"^[A-Z]{2}\z")]
    private static partial Regex Country();

    [GeneratedRegex(@"^data:image/(jpeg|png|webp);base64,[A-Za-z0-9+/]+=*\z")]
    private static partial Regex Photo();
}
