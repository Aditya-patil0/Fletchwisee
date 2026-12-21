using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Workers.Fetch;

/// <summary>
/// Writes fetched jobs with their role matches (steps 4 and 7 of W1), for the Greenhouse boards and the job search
/// APIs alike.
/// </summary>
internal sealed class JobStore(AppDbContext db)
{
    /// <summary>
    /// Stores one batch, in one transaction, so a job is never stored without its role matches: an existing job is not
    /// matched again, so a run that stopped in between would hide it for ever. New jobs are matched, and known ones
    /// whose title changed. Returns how many jobs are new.
    /// </summary>
    /// <param name="source">A code from job_apis.</param>
    /// <param name="batch">Each job once: no two with the same company and external id.</param>
    /// <param name="newForHours">A job posted longer ago than this is stored as already old. See <see cref="UpsertAsync"/>.</param>
    public async Task<int> StoreAsync(
        string source, IReadOnlyList<(int CompanyId, FetchedJob Job)> batch, double newForHours, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var titles = batch.ToDictionary(b => (b.CompanyId, b.Job.ExternalId), b => b.Job.Title);
        var companyIds = batch.Select(b => b.CompanyId).Distinct().ToList();
        var externalIds = batch.Select(b => b.Job.ExternalId).Distinct().ToList();
        var stored = await db.Jobs.AsNoTracking()
            .Where(j => companyIds.Contains(j.CompanyId) && externalIds.Contains(j.ExternalId))
            .Select(j => new { j.Id, j.CompanyId, j.ExternalId, j.Title }).ToListAsync(ct);
        var retitled = stored
            .Where(j => titles.TryGetValue((j.CompanyId, j.ExternalId), out var title) && title != j.Title)
            .Select(j => j.Id).ToList();

        var inserted = await UpsertAsync(source, batch, newForHours, ct);
        if (retitled.Count > 0)
            await db.JobRoleMatches.Where(m => retitled.Contains(m.JobId)).ExecuteDeleteAsync(ct);
        // By id, not by first_seen_at, because a job posted long ago is stored with its old first_seen_at.
        if (inserted.Count + retitled.Count > 0)
            await JobRoleMatcher.MatchJobsAsync(db, [.. inserted, .. retitled], ct);

        await tx.CommitAsync(ct);
        return inserted.Count;
    }

    /// <summary>
    /// Step 4: inserts new jobs and refreshes known ones. Returns the ids of the rows that were inserted.
    /// </summary>
    /// <remarks>
    /// "New" for the prepare worker means first_seen_at is recent. A job that was posted more than
    /// <paramref name="newForHours"/> ago is stored as already old: its first_seen_at is its posted time. Otherwise
    /// adding a company, or a company's second fetch after the first one kept only the last day, would make its whole
    /// old board look new and be emailed. The job search APIs often give only the start of a description, so a longer
    /// one that is already stored for the job stays.
    /// </remarks>
    private async Task<List<long>> UpsertAsync(
        string source, IReadOnlyList<(int CompanyId, FetchedJob Job)> batch, double newForHours, CancellationToken ct)
    {
        var companyIds = batch.Select(b => b.CompanyId).ToArray();
        var jobs = batch.Select(b => b.Job).ToArray();
        var externalIds = jobs.Select(j => j.ExternalId).ToArray();
        var titles = jobs.Select(j => j.Title).ToArray();
        var locations = jobs.Select(j => j.Location).ToArray();
        var modes = jobs.Select(j => j.WorkMode).ToArray();
        // As text, because unnest would flatten an array of arrays.
        var countries = jobs.Select(j => string.Join(',', j.RemoteCountries ?? RemoteRegions.For(j.WorkMode, j.Location, j.Title))).ToArray();
        var departments = jobs.Select(j => j.Department).ToArray();
        var urls = jobs.Select(j => j.Url).ToArray();
        var descriptions = jobs.Select(j => j.DescriptionText).ToArray();
        // Npgsql accepts only UTC offsets for timestamptz.
        var posted = jobs.Select(j => j.PostedAt?.ToUniversalTime()).ToArray();
        var keepLonger = source != JobApi.Greenhouse;

        // xmax = 0 is true for a row that was inserted and false for one that was updated by ON CONFLICT.
        var rows = await db.Database.SqlQuery<UpsertedJob>($"""
            INSERT INTO jobs (company_id, external_id, source, title, location, work_mode, remote_countries, department, url,
                              description_text, posted_at, first_seen_at, last_seen_at, is_active)
            SELECT x.company_id, x.external_id, {source}, x.title, x.location, x.work_mode, string_to_array(x.remote_countries, ','), x.department, x.url,
                   x.description_text, x.posted_at,
                   CASE WHEN x.posted_at < now() - ({newForHours} * interval '1 hour') THEN x.posted_at ELSE now() END,
                   now(), true
            FROM unnest({companyIds}, {externalIds}, {titles}, {locations}, {modes}, {countries}, {departments}, {urls}, {descriptions}, {posted})
                 AS x(company_id, external_id, title, location, work_mode, remote_countries, department, url, description_text, posted_at)
            ON CONFLICT (company_id, external_id) DO UPDATE
              SET last_seen_at = now(), is_active = true, source = EXCLUDED.source, title = EXCLUDED.title, location = EXCLUDED.location,
                  work_mode = EXCLUDED.work_mode, remote_countries = EXCLUDED.remote_countries, department = EXCLUDED.department, url = EXCLUDED.url,
                  description_text = CASE WHEN {keepLonger} AND length(jobs.description_text) > coalesce(length(EXCLUDED.description_text), 0)
                                          THEN jobs.description_text ELSE EXCLUDED.description_text END
            RETURNING id AS "Id", (xmax = 0) AS "Inserted"
            """).ToListAsync(ct);

        return rows.Where(r => r.Inserted).Select(r => r.Id).ToList();
    }

    private sealed record UpsertedJob(long Id, bool Inserted);
}
