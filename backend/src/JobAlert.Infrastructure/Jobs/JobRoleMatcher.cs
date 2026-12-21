using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Stores which roles each job matches (the job_roles table), by phrase search on the title.
/// Raw SQL, because LINQ cannot express unnest or phraseto_tsquery. Used by the fetch worker for the jobs a run
/// stored, and by the admin API to rebuild the matches of a role after its keywords changed.
/// </summary>
public static class JobRoleMatcher
{
    /// <summary>
    /// Which of these titles match at least one active role. The same phrase search as below, for jobs that are not
    /// stored yet: a job search API also returns jobs that nobody here looks for.
    /// </summary>
    public static async Task<HashSet<string>> TitlesWithRoleAsync(AppDbContext db, string[] titles, CancellationToken ct) =>
        (await db.Database.SqlQuery<string>($"""
            SELECT t.title AS "Value"
            FROM unnest({titles}) t(title)
            WHERE EXISTS (
                SELECT 1 FROM roles r CROSS JOIN LATERAL unnest(r.title_keywords) kw
                WHERE r.is_active AND to_tsvector('english', t.title) @@ phraseto_tsquery('english', kw))
            """).ToListAsync(ct)).ToHashSet();

    /// <summary>Matches the given jobs with every active role. Existing matches are kept.</summary>
    public static Task<int> MatchJobsAsync(AppDbContext db, long[] jobIds, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO job_roles (job_id, role_id)
            SELECT j.id, r.id
            FROM jobs j
            CROSS JOIN roles r
            CROSS JOIN LATERAL unnest(r.title_keywords) kw
            WHERE j.id = ANY({jobIds})
              AND r.is_active
              AND j.title_tsv @@ phraseto_tsquery('english', kw)
            ON CONFLICT DO NOTHING
            """, ct);

    /// <summary>
    /// Rebuilds the matches of one role for the jobs first seen since <paramref name="since"/>: removes them, then
    /// matches again with the role's current keywords (none, if the role is inactive). Older jobs are left alone.
    /// Returns how many matches were removed and added. Runs in the caller's transaction, if there is one.
    /// </summary>
    public static async Task<(int Removed, int Added)> RebuildRoleAsync(
        AppDbContext db, int roleId, DateTimeOffset since, CancellationToken ct)
    {
        var removed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM job_roles jr
            USING jobs j
            WHERE jr.role_id = {roleId} AND j.id = jr.job_id AND j.first_seen_at >= {since}
            """, ct);
        var added = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO job_roles (job_id, role_id)
            SELECT DISTINCT j.id, r.id
            FROM roles r
            CROSS JOIN LATERAL unnest(r.title_keywords) kw
            JOIN jobs j ON j.first_seen_at >= {since}
                       AND j.title_tsv @@ phraseto_tsquery('english', kw)
            WHERE r.id = {roleId} AND r.is_active
            ON CONFLICT DO NOTHING
            """, ct);
        return (removed, added);
    }
}
