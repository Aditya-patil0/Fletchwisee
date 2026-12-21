using System.Globalization;
using System.Text.RegularExpressions;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Profile;

/// <summary>Saves the answers from onboarding and the profile tab.</summary>
public partial class ProfileWriter(AppDbContext db, PhoneProtector phones)
{
    /// <summary>When each alert goes out, in the user's timezone.</summary>
    private static readonly Dictionary<string, TimeOnly> SlotTimes = new()
    {
        ["morning"] = new(7, 30),
        ["afternoon"] = new(13, 30),
        ["evening"] = new(18, 30),
    };

    /// <summary>Saves the given sections in one transaction. Returns a message for the user if it cannot.</summary>
    public async Task<string?> SaveAsync(Guid userId, SaveDetailsRequest request, CancellationToken ct)
    {
        request = Tidy(request);
        if (request.Preferences is not null || request.Skills is not null)
        {
            var limits = ProfileLimits.From(await db.AppLimits.AsNoTracking().ToListAsync(ct));
            if (Exceeds(request, limits) is { } tooMany) return tooMany;
        }

        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        var preferences = await db.UserPreferences.SingleOrDefaultAsync(p => p.UserId == userId, ct);
        if (preferences is null && (request.Preferences ?? (object?)request.Skills) is not null)
            db.UserPreferences.Add(preferences = new UserPreferences { UserId = userId });

        if (request.Profile is { } profile) Apply(user, profile);
        if (request.Preferences is { } job && await ApplyAsync(preferences!, job, ct) is { } roleProblem) return roleProblem;
        if (request.Skills is { } skills && await ApplyAsync(preferences!, skills, ct) is { } typeProblem) return typeProblem;
        if (request.AlertSlots is { } slots)
        {
            if (user.City is null || preferences?.Experience is null
                || !(request.Preferences is not null || await db.UserRoles.AnyAsync(r => r.UserId == userId, ct)))
                return "Please finish the earlier steps first.";
            if (await ApplySlotsAsync(user, slots.Distinct().ToArray(), ct) is { } slotProblem) return slotProblem;
            user.OnboardingCompleted = true;
        }

        var now = DateTimeOffset.UtcNow;
        user.UpdatedAt = now;
        if (preferences is not null) preferences.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Takes out entries that are there twice ("React" and "react"), so they do not count twice for the limits, and the
    /// cities of someone who only wants remote jobs, as the form does.
    /// </summary>
    private static SaveDetailsRequest Tidy(SaveDetailsRequest request) => request with
    {
        Preferences = request.Preferences is { } job
            ? job with { Locations = job.WorkModes.All(m => m == "remote") ? [] : Unique(job.Locations) }
            : null,
        Skills = request.Skills is { } skills
            ? skills with { Skills = Unique(skills.Skills), DreamCompanies = Unique(skills.DreamCompanies) }
            : null,
    };

    private static string[] Unique(string[] values) =>
        values.Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>The limits the admins set. Returns a message for the user when an answer is over or under one.</summary>
    private static string? Exceeds(SaveDetailsRequest request, ProfileLimits limits)
    {
        if (request.Preferences is { } job && job.Locations.Length > limits.LocationsMax)
            return $"Choose at most {limits.LocationsMax} preferred {(limits.LocationsMax == 1 ? "city" : "cities")}.";
        if (request.Skills is not { } skills) return null;
        if (skills.Skills.Length < limits.SkillsMin || skills.Skills.Length > limits.SkillsMax)
            return limits.SkillsMin == limits.SkillsMax
                ? $"Add exactly {limits.SkillsMin} top skills."
                : $"Add {limits.SkillsMin} to {limits.SkillsMax} top skills.";
        if (skills.DreamCompanies.Length > limits.DreamCompaniesMax)
            return $"Add at most {limits.DreamCompaniesMax} dream companies.";
        return null;
    }

    private void Apply(User user, ProfileDetails profile)
    {
        user.FullName = profile.FullName.Trim();
        // Null means that the stored number could not be read, and the user did not enter a new one.
        if (profile.Phone is not null) user.PhoneEncrypted = phones.Protect(profile.Phone, user.Id);
        user.PhoneCountry = profile.PhoneCountry;
        user.PhoneOnWhatsApp = profile.PhoneOnWhatsApp;
        user.City = profile.City.Trim();
        user.LinkedinUrl = string.IsNullOrWhiteSpace(profile.LinkedinUrl) ? null : profile.LinkedinUrl.Trim();
        user.Photo = profile.Photo;
    }

    private async Task<string?> ApplyAsync(UserPreferences preferences, PreferenceDetails job, CancellationToken ct)
    {
        string[] names = string.IsNullOrEmpty(job.SecondaryRole) || job.SecondaryRole == job.PrimaryRole
            ? [job.PrimaryRole]
            : [job.PrimaryRole, job.SecondaryRole];
        var roles = await db.Roles.Where(r => r.IsActive && names.Contains(r.Name)).Select(r => new { r.Id, r.Name }).ToListAsync(ct);
        if (roles.Count != names.Length) return "This role is not available any more. Please choose another one.";

        var current = await db.UserRoles.Where(r => r.UserId == preferences.UserId).ToListAsync(ct);
        db.UserRoles.RemoveRange(current.Where(c => roles.All(r => r.Id != c.RoleId)));
        foreach (var role in roles)
        {
            var row = current.Find(c => c.RoleId == role.Id);
            if (row is null) db.UserRoles.Add(row = new UserRole { UserId = preferences.UserId, RoleId = role.Id });
            row.IsPrimary = role.Name == job.PrimaryRole;
        }

        preferences.WorkModes = job.WorkModes.Distinct().ToArray();
        preferences.PreferredLocations = job.Locations;
        return null;
    }

    private async Task<string?> ApplyAsync(UserPreferences preferences, SkillDetails skills, CancellationToken ct)
    {
        var codes = skills.CompanyTypes.Distinct().ToArray();
        var typeIds = await db.CompanyTypes.Where(t => t.Id != CompanyType.OtherId && codes.Contains(t.Code)).Select(t => t.Id).ToListAsync(ct);
        if (typeIds.Count != codes.Length) return "This company type is not available.";

        var current = await db.UserCompanyTypes.Where(t => t.UserId == preferences.UserId).ToListAsync(ct);
        db.UserCompanyTypes.RemoveRange(current.Where(c => !typeIds.Contains(c.CompanyTypeId)));
        db.UserCompanyTypes.AddRange(typeIds.Except(current.Select(c => c.CompanyTypeId))
            .Select(id => new UserCompanyType { UserId = preferences.UserId, CompanyTypeId = id }));

        preferences.Skills = skills.Skills;
        preferences.Experience = skills.Experience;
        preferences.ExperienceYears = ReadYears(skills.Experience);
        preferences.DreamCompanies = skills.DreamCompanies;
        preferences.Qualification = skills.Qualification;
        return null;
    }

    private async Task<string?> ApplySlotsAsync(User user, string[] slots, CancellationToken ct)
    {
        var allowed = await db.Plans.Where(p => p.Id == user.PlanId).Select(p => p.MaxSlotsPerDay).SingleAsync(ct);
        if (slots.Length > allowed) return "Your plan does not include this many alerts a day.";
        // With one alert a day there is nothing to choose: it is the morning.
        if (allowed == 1 && slots[0] != "morning") return "Your plan sends one alert a day, in the morning.";

        var current = await db.NotificationSchedules
            .Where(s => s.UserId == user.Id && s.SlotType != NotificationSchedule.OnDemand).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var row in current)
        {
            var enabled = slots.Contains(row.SlotType);
            if (row.IsEnabled == enabled) continue;
            row.IsEnabled = enabled;
            row.UpdatedAt = now;
            // A time switched off while it waits to be prepared must not still send: W2 claims pending rows.
            if (!enabled && row.Status == "pending")
            {
                row.Status = "idle";
                row.NextRunAt = null;
            }
        }
        db.NotificationSchedules.AddRange(slots.Except(current.Select(s => s.SlotType))
            .Select(slot => new NotificationSchedule { UserId = user.Id, SlotType = slot, LocalTime = SlotTimes[slot] }));
        return null;
    }

    /// <summary>The lower end in whole years: "Fresher" is 0, "3–5 yrs" is 3, "4.5 yrs" is 4.</summary>
    private static short ReadYears(string experience) =>
        FirstNumber().Match(experience) is { Success: true } match
            ? Math.Min(short.Parse(match.Value, CultureInfo.InvariantCulture), (short)60)
            : (short)0;

    [GeneratedRegex(@"\d{1,3}")]
    private static partial Regex FirstNumber();
}
