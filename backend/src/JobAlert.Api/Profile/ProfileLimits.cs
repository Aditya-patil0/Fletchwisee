using JobAlert.Core.Entities;

namespace JobAlert.Api.Profile;

/// <summary>
/// How much a user may enter in the profile. Admins change these on the Limits tab; the API enforces them when the
/// answers are saved, and the app reads them from the dashboard so its forms show the same numbers.
/// </summary>
/// <param name="SkillsMin">Fewest top skills.</param>
/// <param name="SkillsMax">Most top skills.</param>
/// <param name="LocationsMax">Most preferred cities.</param>
/// <param name="DreamCompaniesMax">Most dream companies.</param>
public record ProfileLimits(int SkillsMin, int SkillsMax, int LocationsMax, int DreamCompaniesMax)
{
    public const string SkillsMinKey = "skills_min";
    public const string SkillsMaxKey = "skills_max";
    public const string LocationsMaxKey = "locations_max";
    public const string DreamCompaniesMaxKey = "dream_companies_max";

    /// <summary>What applies while no admin changed a value.</summary>
    public static readonly ProfileLimits Defaults = new(3, 6, 2, 20);

    /// <summary>The widest each value may be set to. They also protect the API from an oversized list.</summary>
    public static readonly ProfileLimits Ceilings = new(10, 30, 10, 100);

    /// <summary>The smallest each value may be set to.</summary>
    public static readonly ProfileLimits Floors = new(1, 1, 1, 1);

    /// <summary>Applies the stored rows over the defaults. Unknown keys are ignored.</summary>
    public static ProfileLimits From(IEnumerable<AppLimit> rows)
    {
        var values = rows.ToDictionary(r => r.Key, r => r.Value);
        int Get(string key, int fallback) => values.TryGetValue(key, out var v) ? v : fallback;
        return new ProfileLimits(
            Get(SkillsMinKey, Defaults.SkillsMin), Get(SkillsMaxKey, Defaults.SkillsMax),
            Get(LocationsMaxKey, Defaults.LocationsMax), Get(DreamCompaniesMaxKey, Defaults.DreamCompaniesMax));
    }

    public IEnumerable<KeyValuePair<string, int>> Pairs() =>
    [
        new(SkillsMinKey, SkillsMin), new(SkillsMaxKey, SkillsMax),
        new(LocationsMaxKey, LocationsMax), new(DreamCompaniesMaxKey, DreamCompaniesMax),
    ];

    /// <summary>Why these values cannot be saved, or null.</summary>
    public string? Problem()
    {
        void Check(string name, int value, int floor, int ceiling, ref string? problem)
        {
            if (problem is null && (value < floor || value > ceiling)) problem = $"{name} must be between {floor} and {ceiling}.";
        }

        string? problem = null;
        Check("Fewest top skills", SkillsMin, Floors.SkillsMin, Ceilings.SkillsMin, ref problem);
        Check("Most top skills", SkillsMax, Floors.SkillsMax, Ceilings.SkillsMax, ref problem);
        Check("Most preferred cities", LocationsMax, Floors.LocationsMax, Ceilings.LocationsMax, ref problem);
        Check("Most dream companies", DreamCompaniesMax, Floors.DreamCompaniesMax, Ceilings.DreamCompaniesMax, ref problem);
        if (problem is null && SkillsMin > SkillsMax) problem = "The fewest top skills cannot be more than the most.";
        return problem;
    }
}
