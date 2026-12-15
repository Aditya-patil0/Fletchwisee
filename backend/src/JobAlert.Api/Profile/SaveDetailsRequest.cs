using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace JobAlert.Api.Profile;

/// <summary>Parts that are left out stay as they are.</summary>
/// <param name="AlertSlots">morning, afternoon, evening. Choosing them is the last onboarding step and completes it.</param>
public partial record SaveDetailsRequest(
    ProfileDetails? Profile, PreferenceDetails? Preferences, SkillDetails? Skills, string[]? AlertSlots) : IValidatableObject
{
    private const int MaxPhotoLength = 60_000;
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
            if (p.LinkedinUrl?.Length > 300) yield return Invalid("profile.linkedinUrl");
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
            if (!IsText(s.Experience, 20)) yield return Invalid("skills.experience");
            if (!IsList(s.CompanyTypes, 1, 10, 20)) yield return Invalid("skills.companyTypes");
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

    [GeneratedRegex(@"^\+[0-9]{7,19}\z")]
    private static partial Regex Phone();

    [GeneratedRegex(@"^[A-Z]{2}\z")]
    private static partial Regex Country();

    [GeneratedRegex(@"^data:image/(jpeg|png|webp);base64,[A-Za-z0-9+/]+=*\z")]
    private static partial Regex Photo();
}
