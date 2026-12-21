using System.ComponentModel.DataAnnotations;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs.Search;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>What the job search APIs are asked for. All values are sent, and all are saved.</summary>
public record JobSearchValues(
    [Required] string[] SearchTerms, [Required] string[] Countries, [Required] string[] Locations,
    int MaxAgeDays, int ResultsPerPage, int KeepDays)
{
    public static JobSearchValues From(JobSearchSettings s) =>
        new(s.SearchTerms, s.Countries, s.Locations, s.MaxAgeDays, s.ResultsPerPage, s.KeepDays);
}

/// <summary>A saved key as an admin sees it: never the key itself, only its last characters.</summary>
/// <param name="IsReadable">False when it was stored with another Encryption:Key, so it has to be entered again.</param>
public record SavedKey(bool IsSet, bool IsReadable, string? Ending);

/// <param name="AppId">Null when the API has no app id (or, for Bright Data, zone).</param>
/// <param name="ApiKey">Null for the job boards, which need no key.</param>
/// <param name="SearchCount">All searches (words times places). A run makes <paramref name="CallsPerRun"/> of them.</param>
/// <param name="OpenJobs">Jobs found here that are open now.</param>
public record JobApiDto(
    string Code, string Name, bool IsEnabled, SavedKey? AppId, SavedKey? ApiKey, bool NeedsAppId, int CallsPerRun, int? MonthlyLimit,
    int CallsThisMonth, int DefaultCallsPerRun, int? DefaultMonthlyLimit, int SearchCount, int OpenJobs,
    DateTimeOffset? LastRunAt, string? LastStatus, string? LastError, int LastCalls, int LastJobs, int LastNewJobs, int ConsecutiveFailures);

public record NumberRange(int Min, int Max);

/// <summary>What each value may be, for the form.</summary>
public record JobSearchRanges(
    NumberRange SearchTerms, NumberRange Locations, NumberRange MaxAgeDays, NumberRange ResultsPerPage, NumberRange KeepDays,
    NumberRange CallsPerRun, NumberRange MonthlyLimit, string[] Countries);

/// <param name="RunsPerDay">Fetch runs a day, to tell how many searches a day an API makes.</param>
public record JobSearchAnswer(
    JobSearchValues Settings, JobSearchValues Defaults, JobSearchRanges Ranges, List<JobApiDto> Apis, int RunsPerDay);

/// <summary>Null leaves a value as it is. An empty key removes the saved one, and a monthly limit of 0 removes the limit.</summary>
public record JobApiRequest(bool? IsEnabled, int? CallsPerRun, int? MonthlyLimit, string? AppId, string? ApiKey);

/// <summary>One search with the saved keys. Nothing is stored.</summary>
/// <param name="Matching">How many of the jobs match a role, so would be kept.</param>
public record JobApiTest(bool Works, string Search, int Jobs, int Matching, string? Error, int CallsThisMonth);

/// <summary>
/// The job search APIs and what they are asked for: the Settings page of the admins. Every change is audited, without
/// the keys. The fetch worker reads the values at the start of each run, so a change needs no restart.
/// </summary>
public sealed class JobSearchAdmin(
    AppDbContext db, AdminAudit audit, ApiKeyProtector keys, IEnumerable<IJobSearchApi> apis)
{
    private const int MaxTermLength = 100;
    private const int MinKeyLength = 4;
    private const int MaxKeyLength = 200;

    public static readonly JobSearchRanges Ranges = new(
        SearchTerms: new(1, 50), Locations: new(1, 20), MaxAgeDays: new(1, 30), ResultsPerPage: new(10, 50), KeepDays: new(3, 60),
        CallsPerRun: new(1, 100), MonthlyLimit: new(1, 1_000_000), AdzunaApi.Countries);

    private static readonly string[] Order = [JobApi.Adzuna, JobApi.GoogleJobs, JobApi.JSearch, JobApi.BrightData, .. JobApi.Boards];

    private readonly JobApiBudget _budget = new(db);

    public async Task<JobSearchAnswer> GetAsync(CancellationToken ct)
    {
        var settings = await db.JobSearchSettings.AsNoTracking().SingleOrDefaultAsync(ct) ?? JobSearchSettings.Defaults;
        var rows = await db.JobApis.AsNoTracking().ToListAsync(ct);
        var open = await db.Jobs.AsNoTracking().Where(j => j.IsActive).GroupBy(j => j.Source)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var month = JobApiBudget.ThisMonth;
        var used = await db.JobApiCalls.AsNoTracking().Where(c => c.Month == month).ToDictionaryAsync(c => c.Code, c => c.Calls, ct);
        return new JobSearchAnswer(
            JobSearchValues.From(settings), JobSearchValues.From(JobSearchSettings.Defaults), Ranges,
            rows.OrderBy(r => Array.IndexOf(Order, r.Code)).Select(r => ToDto(r, settings, open.GetValueOrDefault(r.Code), used.GetValueOrDefault(r.Code))).ToList(),
            Workers.Fetch.SlotScheduler.SlotTypes.Length);
    }

    public async Task<Outcome<JobSearchAnswer>> UpdateSettingsAsync(Guid actorId, JobSearchValues request, CancellationToken ct)
    {
        var values = request with
        {
            SearchTerms = Tidy(request.SearchTerms, lower: true),
            Countries = Tidy(request.Countries, lower: true),
            Locations = Tidy(request.Locations, lower: false),
        };
        if (ProblemWith(values) is { } problem) return Outcome<JobSearchAnswer>.Fail(StatusCodes.Status400BadRequest, problem);

        var row = await db.JobSearchSettings.SingleOrDefaultAsync(ct);
        if (row is null) db.JobSearchSettings.Add(row = new JobSearchSettings());
        var before = JobSearchValues.From(row);
        if (!Same(before, values))
        {
            row.SearchTerms = values.SearchTerms;
            row.Countries = values.Countries;
            row.Locations = values.Locations;
            row.MaxAgeDays = values.MaxAgeDays;
            row.ResultsPerPage = values.ResultsPerPage;
            row.KeepDays = values.KeepDays;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            audit.Record(actorId, "job-search.update", "job_search", "settings", before, values);
            await db.SaveChangesAsync(ct);
        }
        return Outcome<JobSearchAnswer>.Ok(await GetAsync(ct));
    }

    public async Task<Outcome<JobSearchAnswer>> UpdateApiAsync(Guid actorId, string code, JobApiRequest request, CancellationToken ct)
    {
        static Outcome<JobSearchAnswer> Bad(string title) => Outcome<JobSearchAnswer>.Fail(StatusCodes.Status400BadRequest, title);

        var row = await db.JobApis.SingleOrDefaultAsync(a => a.Code == code, ct);
        if (row is null) return Outcome<JobSearchAnswer>.Fail(StatusCodes.Status404NotFound, "That job API does not exist.");
        var api = apis.FirstOrDefault(a => a.Code == code);
        var appId = request.AppId?.Trim();
        var apiKey = request.ApiKey?.Trim();

        if (api is null && (appId ?? apiKey) is not null) return Bad($"{JobApi.NameOf(code)} needs no key.");
        if (api is { TakesAppId: false } && appId is not null) return Bad($"{JobApi.NameOf(code)} has no app id.");
        if (KeyProblem(code == JobApi.BrightData ? "zone" : "app id", appId) is { } idProblem) return Bad(idProblem);
        if (KeyProblem("key", apiKey) is { } keyProblem) return Bad(keyProblem);
        if (api is not null && request.CallsPerRun is { } calls && !InRange(calls, Ranges.CallsPerRun))
            return Bad($"Searches per run must be between {Ranges.CallsPerRun.Min} and {Ranges.CallsPerRun.Max}.");
        if (api is not null && request.MonthlyLimit is { } limit and not 0 && !InRange(limit, Ranges.MonthlyLimit))
            return Bad($"The monthly limit must be between {Ranges.MonthlyLimit.Min} and {Ranges.MonthlyLimit.Max}.");

        var before = new Snapshot(JobApi.NameOf(code), row.IsEnabled, row.CallsPerRun, row.MonthlyLimit, SetOrNot(row.AppIdEncrypted), SetOrNot(row.ApiKeyEncrypted));
        var after = before;
        if (request.IsEnabled is { } isEnabled) after = after with { IsEnabled = isEnabled };
        if (api is not null && request.CallsPerRun is { } callsPerRun) after = after with { CallsPerRun = callsPerRun };
        if (api is not null && request.MonthlyLimit is { } monthlyLimit) after = after with { MonthlyLimit = monthlyLimit == 0 ? null : monthlyLimit };
        if (IsChange(appId, row.AppIdEncrypted, keys.AppId(row))) after = after with { AppId = appId == "" ? "removed" : "changed" };
        if (IsChange(apiKey, row.ApiKeyEncrypted, keys.ApiKey(row))) after = after with { ApiKey = apiKey == "" ? "removed" : "changed" };

        if (after != before)
        {
            row.IsEnabled = after.IsEnabled;
            row.CallsPerRun = after.CallsPerRun;
            row.MonthlyLimit = after.MonthlyLimit;
            if (after.AppId != before.AppId) keys.SetAppId(row, appId);
            if (after.ApiKey != before.ApiKey) keys.SetApiKey(row, apiKey);
            if (after.AppId != before.AppId || after.ApiKey != before.ApiKey
                || (row.LastStatus == "limit" && after.MonthlyLimit != before.MonthlyLimit))
            {
                // What went wrong with the old key says nothing about the new one.
                row.ConsecutiveFailures = 0;
                row.LastStatus = null;
                row.LastError = null;
            }
            row.UpdatedAt = DateTimeOffset.UtcNow;
            audit.Record(actorId, "job-api.update", "job_api", code, before, after);
            await db.SaveChangesAsync(ct);
        }
        return Outcome<JobSearchAnswer>.Ok(await GetAsync(ct));
    }

    /// <summary>Makes the first search with the saved keys, so an admin sees at once whether they work. It uses one search of the account.</summary>
    public async Task<Outcome<JobApiTest>> TestAsync(string code, CancellationToken ct)
    {
        static Outcome<JobApiTest> Fail(int status, string title) => Outcome<JobApiTest>.Fail(status, title);

        var row = await db.JobApis.AsNoTracking().SingleOrDefaultAsync(a => a.Code == code, ct);
        var api = apis.FirstOrDefault(a => a.Code == code);
        if (row is null || api is null) return Fail(StatusCodes.Status404NotFound, "That job API cannot be tested.");
        var (appId, apiKey) = (keys.AppId(row), keys.ApiKey(row));
        if (apiKey is null || (api.NeedsAppId && appId is null))
            return Fail(StatusCodes.Status400BadRequest, api.NeedsAppId ? "Save the app id and the key first." : "Save the key first.");

        var settings = await db.JobSearchSettings.AsNoTracking().SingleOrDefaultAsync(ct) ?? JobSearchSettings.Defaults;
        var search = new JobSearch(
            settings.SearchTerms.FirstOrDefault() ?? "software engineer",
            (api.SearchesByCountry ? settings.Countries : settings.Locations).FirstOrDefault() ?? (api.SearchesByCountry ? "in" : "India"),
            settings.MaxAgeDays, settings.ResultsPerPage);
        var place = api.SearchesByCountry ? search.Place.ToUpperInvariant() : search.Place;
        var callsLeft = await _budget.TakeAsync(code, ct);
        var result = callsLeft is null
            ? JobSearchResult.Fail(JobSourceFailure.RateLimited, $"{JobApiBudget.LimitReached}. Raise the limit, or wait for the next month.")
            : await api.SearchAsync(search with { MaxCalls = callsLeft.Value }, new JobApiKeys(appId, apiKey), ct);
        await _budget.AddRetriesAsync(code, result.Calls - 1, ct);
        var matching = result.Jobs.Count == 0 ? []
            : await Infrastructure.Jobs.JobRoleMatcher.TitlesWithRoleAsync(db, result.Jobs.Select(j => j.Job.Title).Distinct().ToArray(), ct);
        var month = JobApiBudget.ThisMonth;
        var used = await db.JobApiCalls.Where(c => c.Code == code && c.Month == month).Select(c => c.Calls).SingleOrDefaultAsync(ct);
        return Outcome<JobApiTest>.Ok(new JobApiTest(
            result.IsSuccess, $"{search.Term} in {place}", result.Jobs.Count,
            result.Jobs.Count(j => matching.Contains(j.Job.Title)), result.Error, used));
    }

    private sealed record Snapshot(string Name, bool IsEnabled, int CallsPerRun, int? MonthlyLimit, string AppId, string ApiKey);

    /// <summary>An empty value removes what is stored, also a key that cannot be read any more.</summary>
    private static bool IsChange(string? wanted, string? stored, string? readable) =>
        wanted is not null && (wanted == "" ? stored is not null : wanted != readable);

    private static string SetOrNot(string? stored) => stored is null ? "not set" : "set";

    private JobApiDto ToDto(JobApi row, JobSearchSettings settings, int openJobs, int callsThisMonth)
    {
        var api = apis.FirstOrDefault(a => a.Code == row.Code);
        var places = api is null ? 0 : (api.SearchesByCountry ? settings.Countries : settings.Locations).Length;
        (int CallsPerRun, int MonthlyLimit)? defaults = JobApi.Defaults.TryGetValue(row.Code, out var values) ? values : null;
        return new JobApiDto(
            row.Code, JobApi.NameOf(row.Code), row.IsEnabled,
            api is { TakesAppId: true } ? ToSavedKey(row.AppIdEncrypted, keys.AppId(row)) : null,
            api is null ? null : ToSavedKey(row.ApiKeyEncrypted, keys.ApiKey(row)),
            api is { NeedsAppId: true }, row.CallsPerRun, row.MonthlyLimit, callsThisMonth, defaults?.CallsPerRun ?? 0, defaults?.MonthlyLimit,
            settings.SearchTerms.Length * places, openJobs,
            row.LastRunAt, row.LastStatus, row.LastError, row.LastCalls, row.LastJobs, row.LastNewJobs, row.ConsecutiveFailures);
    }

    /// <summary>The ending is shown only when the rest of the key is long enough to stay secret.</summary>
    private static SavedKey ToSavedKey(string? stored, string? value) =>
        new(stored is not null, stored is null || value is not null, value is { Length: >= 16 } ? value[^4..] : null);

    private static string? KeyProblem(string what, string? value) =>
        string.IsNullOrEmpty(value) ? null
        : value.Length is < MinKeyLength or > MaxKeyLength || value.Any(c => c is <= ' ' or > '~')
            ? $"That is not a valid {what}: {MinKeyLength} to {MaxKeyLength} letters, digits or signs, without spaces." : null;

    /// <summary>Without spaces around, empty entries and repeats.</summary>
    private static string[] Tidy(string[] values, bool lower) =>
        values.Select(v => string.Join(' ', (v ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Select(v => lower ? v.ToLowerInvariant() : v)
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static bool InRange(int value, NumberRange range) => value >= range.Min && value <= range.Max;

    private static string? ProblemWith(JobSearchValues v)
    {
        static string? List(string what, string[] values, NumberRange range) =>
            !InRange(values.Length, range) ? $"Enter {range.Min} to {range.Max} {what}."
            : values.Any(x => x.Length > MaxTermLength) ? $"Each of the {what} may have at most {MaxTermLength} characters." : null;
        static string? Number(string what, int value, NumberRange range) =>
            InRange(value, range) ? null : $"{what} must be between {range.Min} and {range.Max}.";

        var unknown = v.Countries.Except(AdzunaApi.Countries).ToList();
        return List("search words", v.SearchTerms, Ranges.SearchTerms)
            ?? (v.Countries.Length == 0 ? "Enter at least one country." : null)
            ?? (unknown.Count > 0 ? $"Adzuna has no jobs for: {string.Join(", ", unknown)}. It knows {string.Join(", ", AdzunaApi.Countries)}." : null)
            ?? List("locations", v.Locations, Ranges.Locations)
            ?? Number("The age of the jobs", v.MaxAgeDays, Ranges.MaxAgeDays)
            ?? Number("Jobs per search", v.ResultsPerPage, Ranges.ResultsPerPage)
            ?? Number("The days to keep a job", v.KeepDays, Ranges.KeepDays);
    }

    private static bool Same(JobSearchValues a, JobSearchValues b) =>
        a.SearchTerms.SequenceEqual(b.SearchTerms) && a.Countries.SequenceEqual(b.Countries) && a.Locations.SequenceEqual(b.Locations)
        && (a.MaxAgeDays, a.ResultsPerPage, a.KeepDays) == (b.MaxAgeDays, b.ResultsPerPage, b.KeepDays);
}
