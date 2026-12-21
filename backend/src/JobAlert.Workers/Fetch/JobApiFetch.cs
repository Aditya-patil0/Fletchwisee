using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Jobs.Search;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Fetch;

/// <summary>What the job search APIs did in one fetch run.</summary>
/// <param name="Used">How many APIs were asked: switched on, with a key.</param>
/// <param name="Failed">How many of them gave nothing at all.</param>
/// <param name="Errors">One line per API that had a problem, also when only some of its searches failed.</param>
/// <param name="StartedFailing">The APIs that have now failed long enough to tell the admins, once.</param>
public sealed record JobApiRun(int Used, int Failed, int JobsSeen, int JobsNew, List<string> Errors, List<string> StartedFailing);

/// <summary>
/// The part of a W1 run that asks the job search APIs (Adzuna, Google Jobs, JSearch, Bright Data). Each API makes a few searches a
/// run, a search word with a place, and the next run goes on where this one stopped, so all of them get their turn
/// within the limits of the accounts. The only filter is our own: a job is kept when its title matches a role.
/// </summary>
public sealed class JobApiFetch(
    AppDbContext db, IEnumerable<IJobSearchApi> apis, ApiKeyProtector keys, IOptions<JobApiOptions> options, ILogger<JobApiFetch> logger)
{
    /// <summary>Google Jobs comes last, because the last link of a job is kept and its links lead to the page to apply.</summary>
    private static readonly string[] Order = [JobApi.Adzuna, JobApi.JSearch, JobApi.BrightData, JobApi.GoogleJobs];

    private readonly JobStore _store = new(db);
    private readonly JobApiBudget _budget = new(db);

    /// <param name="readBoards">The kinds of job boards this run reads. Their companies are then left to them.</param>
    public async Task<JobApiRun> RunAsync(IReadOnlyCollection<string> readBoards, int failuresToSwitchBoard, CancellationToken ct)
    {
        var total = new JobApiRun(0, 0, 0, 0, [], []);
        var rows = await db.JobApis.AsNoTracking().Where(a => a.IsEnabled && !JobApi.Boards.Contains(a.Code)).ToListAsync(ct);
        var settings = await db.JobSearchSettings.AsNoTracking().SingleOrDefaultAsync(ct);
        if (settings is null) return total;

        var companies = new ApiCompanies(db, readBoards);
        var boards = new FoundBoards(db, failuresToSwitchBoard, logger);
        foreach (var row in rows.OrderBy(r => Array.IndexOf(Order, r.Code)))
        {
            var api = apis.FirstOrDefault(a => a.Code == row.Code);
            // Without a key an API is simply not used yet; the admin settings say so.
            if (api is null || row.ApiKeyEncrypted is null || (api.NeedsAppId && row.AppIdEncrypted is null)) continue;

            var outcome = await RunApiAsync(api, row, settings, companies, boards, ct);
            await SaveOutcomeAsync(row, outcome, ct);

            var name = JobApi.NameOf(row.Code);
            if (outcome.Error is not null) total.Errors.Add($"{name}: {outcome.Error}");
            if (outcome.Failed && row.ConsecutiveFailures + 1 == options.Value.AlertAfterRuns)
                total.StartedFailing.Add($"{name} failed in {options.Value.AlertAfterRuns} runs in a row: {outcome.Error}");
            total = total with
            {
                Used = total.Used + (outcome.Calls == 0 && outcome.LimitReached ? 0 : 1),
                Failed = total.Failed + (outcome.Failed ? 1 : 0),
                JobsSeen = total.JobsSeen + outcome.Seen,
                JobsNew = total.JobsNew + outcome.Created,
            };
            logger.LogInformation("Fetch: {Api} made {Calls} searches: {Seen} jobs, {New} new. {Problem}",
                name, outcome.Calls, outcome.Seen, outcome.Created, outcome.Message ?? "No problems");
        }

        var found = await boards.SaveAsync(ct);
        if (found > 0) logger.LogInformation("Fetch: found the job boards of {Count} companies in apply links", found);
        await CloseOldJobsAsync(settings, readBoards, ct);
        return total;
    }

    private sealed record Outcome(int Calls, int Seen, int Created, bool Failed, string? Error, int NextPosition, bool LimitReached = false)
    {
        public string? Message => LimitReached ? string.Join(". ", new[] { JobApiBudget.LimitReached, Error }.OfType<string>()) : Error;
    }

    private async Task<Outcome> RunApiAsync(
        IJobSearchApi api, JobApi row, JobSearchSettings settings, ApiCompanies companies, FoundBoards boards, CancellationToken ct)
    {
        var apiKey = keys.ApiKey(row);
        var appId = keys.AppId(row);
        if (apiKey is null || (api.NeedsAppId && appId is null))
            return new Outcome(0, 0, 0, true, "The saved key cannot be read any more. Enter it again in the admin settings.", row.NextPosition);

        var searches = settings.SearchTerms
            .SelectMany(_ => api.SearchesByCountry ? settings.Countries : settings.Locations, (term, place) => (Term: term, Place: place))
            .ToList();
        if (searches.Count == 0) return new Outcome(0, 0, 0, true, "There is nothing to search for: no search words or no places.", 0);

        var o = options.Value;
        var start = row.NextPosition % searches.Count;
        int calls = 0, worked = 0, seen = 0, created = 0, failedInARow = 0, done = 0;
        string? error = null;
        var limitReached = false;
        for (var i = 0; i < Math.Min(row.CallsPerRun, searches.Count); i++)
        {
            if (await _budget.TakeAsync(api.Code, ct) is not { } callsLeft)
            {
                limitReached = true;
                break;
            }
            if (i > 0 && o.DelayMs > 0) await Task.Delay(o.DelayMs, ct);
            var (term, place) = searches[(start + i) % searches.Count];

            JobSearchResult result;
            var retries = 0;
            try
            {
                result = await api.SearchAsync(
                    new JobSearch(term, place, settings.MaxAgeDays, settings.ResultsPerPage, callsLeft), new JobApiKeys(appId, apiKey), ct);
                retries = result.Calls - 1;
                boards.Collect(result.Jobs);
                if (result.IsSuccess) created += await StoreAsync(api.Code, result.Jobs, settings, companies, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Fetch: storing the jobs of {Api} failed", api.Code);
                db.ChangeTracker.Clear();
                result = JobSearchResult.Fail(JobSourceFailure.BadResponse, $"Could not store the jobs ({ex.GetType().Name})");
            }

            await _budget.AddRetriesAsync(api.Code, retries, ct);
            calls++;
            if (result.IsSuccess)
            {
                worked++;
                seen += result.Jobs.Count;
                failedInARow = 0;
                done = i + 1;
                continue;
            }

            error ??= result.Error;
            // A search the API does not understand would fail again, so the next run does not start with it.
            if (result.Failure == JobSourceFailure.BadResponse) done = i + 1;
            // With a refused key or a used-up limit the other searches fail too.
            if (result.Failure is JobSourceFailure.KeyRefused or JobSourceFailure.RateLimited || ++failedInARow >= o.StopAfterFailures) break;
        }

        if (error is not null && worked > 0) error = $"{calls - worked} of {calls} searches failed. {error}";
        return new Outcome(calls, seen, created, calls > 0 && worked == 0, error, (start + done) % searches.Count, limitReached);
    }

    /// <summary>Keeps the jobs whose title matches a role, with their company. Returns how many are new.</summary>
    private async Task<int> StoreAsync(
        string source, IReadOnlyList<FoundJob> found, JobSearchSettings settings, ApiCompanies companies, CancellationToken ct)
    {
        if (found.Count == 0) return 0;
        var wanted = await JobRoleMatcher.TitlesWithRoleAsync(db, found.Select(f => f.Job.Title).Distinct().ToArray(), ct);
        var matching = found.Where(f => wanted.Contains(f.Job.Title)).ToList();
        if (matching.Count == 0) return 0;

        var batch = (await companies.ResolveAsync(matching, ct))
            // One opening can be in an answer twice, for example from two job sites.
            .GroupBy(b => (b.CompanyId, b.Job.ExternalId))
            .Select(g => g.MaxBy(b => b.Job.DescriptionText?.Length ?? 0))
            .ToList();
        // A job counts as new for as long as the admins ask the APIs for: it was posted lately, and only now found.
        return batch.Count == 0 ? 0 : await _store.StoreAsync(source, batch, settings.MaxAgeDays * 24d, ct);
    }

    private Task SaveOutcomeAsync(JobApi row, Outcome outcome, CancellationToken ct)
    {
        var status = outcome.Failed ? "failed" : outcome.LimitReached ? "limit" : "ok";
        var failures = outcome.Failed ? (short)(row.ConsecutiveFailures + 1)
            : outcome.Calls == 0 && outcome.LimitReached ? row.ConsecutiveFailures : (short)0;
        return db.JobApis.Where(a => a.Code == row.Code).ExecuteUpdateAsync(set => set
            .SetProperty(a => a.NextPosition, outcome.NextPosition)
            .SetProperty(a => a.LastRunAt, DateTimeOffset.UtcNow)
            .SetProperty(a => a.LastStatus, status)
            .SetProperty(a => a.LastError, outcome.Message)
            .SetProperty(a => a.LastCalls, outcome.Calls)
            .SetProperty(a => a.LastJobs, outcome.Seen)
            .SetProperty(a => a.LastNewJobs, outcome.Created)
            .SetProperty(a => a.ConsecutiveFailures, failures), ct);
    }

    /// <summary>
    /// A board that is read tells which jobs are gone; a search does not. So a job that no board looks after is closed
    /// when nothing found it again for some days.
    /// </summary>
    private async Task CloseOldJobsAsync(JobSearchSettings settings, IReadOnlyCollection<string> readBoards, CancellationToken ct)
    {
        var before = DateTimeOffset.UtcNow.AddDays(-settings.KeepDays);
        var closed = await db.Jobs
            .Where(j => j.IsActive && j.LastSeenAt < before
                && !db.Companies.Any(c => c.Id == j.CompanyId && readBoards.Contains(c.AtsType)))
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.IsActive, false), ct);
        if (closed > 0) logger.LogInformation("Fetch: closed {Count} jobs that no search found for {Days} days", closed, settings.KeepDays);
    }
}
