using System.Threading.Channels;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Alerts;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Fetch;

/// <summary>
/// One W1 run: fetch every active company's jobs for a slot, store them, record the run and plan the slot
/// for the prepare worker. Scoped, because it uses the DbContext. <see cref="FetchWorker"/> only owns the timer.
/// </summary>
public sealed class FetchProcessor
{
    /// <summary>Key of the session advisory lock that allows one fetch run at a time across instances.</summary>
    public const long AdvisoryLockKey = 7_301_001;

    private readonly AppDbContext _db;
    private readonly IJobSource _source;
    private readonly FetchOptions _options;
    private readonly ILogger<FetchProcessor> _logger;
    private readonly AdminAlerts? _alerts;

    /// <param name="alerts">Emails the admins when a run fails or a company starts failing. Null sends none.</param>
    public FetchProcessor(
        AppDbContext db, IJobSource source, IOptions<FetchOptions> options, ILogger<FetchProcessor> logger,
        AdminAlerts? alerts = null)
    {
        _db = db;
        _source = source;
        _options = options.Value;
        _logger = logger;
        _alerts = alerts;
    }

    /// <summary>The timer entry point: runs the earliest slot that is due, if any.</summary>
    public async Task<FetchRunResult> RunDueSlotAsync(CancellationToken ct)
    {
        if (await FindDueSlotAsync(ct) is null) return FetchRunResult.None;

        return await WithLockAsync(async () =>
        {
            // Holding the lock means nobody else is fetching, so a row still "running" was left by a crash.
            await FailOrphanRunsAsync(ct);

            // Check again: another instance may have finished this slot while we waited for the lock.
            var slot = await FindDueSlotAsync(ct);
            return slot is null ? FetchRunResult.None : await RunAsync(slot, ct);
        }, ct);
    }

    /// <summary>Runs a slot now, without the "is it due" check (the lock still applies). Used by tests.</summary>
    public Task<FetchRunResult> RunSlotAsync(string slot, CancellationToken ct) =>
        WithLockAsync(() => RunAsync(slot, ct), ct);

    // ---- due check and lock ------------------------------------------------

    private async Task<string?> FindDueSlotAsync(CancellationToken ct)
    {
        var tz = _options.TimeZone;
        var now = await DbNowAsync(ct);
        var nowLocal = (await _db.Database
            .SqlQuery<TimeOnly>($"SELECT (now() AT TIME ZONE {tz})::time AS \"Value\"").ToListAsync(ct)).Single();
        var dayStart = (await _db.Database
            .SqlQuery<DateTimeOffset>($"SELECT date_trunc('day', now() AT TIME ZONE {tz}) AT TIME ZONE {tz} AS \"Value\"")
            .ToListAsync(ct)).Single();

        var runs = await _db.FetchRuns.AsNoTracking()
            .Where(r => r.StartedAt >= dayStart)
            .Select(r => new SlotRunInfo(r.SlotType, r.Status, r.StartedAt, r.FinishedAt))
            .ToListAsync(ct);

        return SlotScheduler.FindDueSlot(nowLocal, now, _options, runs);
    }

    private async Task<DateTimeOffset> DbNowAsync(CancellationToken ct) =>
        (await _db.Database.SqlQuery<DateTimeOffset>($"SELECT now() AS \"Value\"").ToListAsync(ct)).Single();

    /// <summary>
    /// Holds a session-level advisory lock for the whole run. The lock belongs to the connection, so the
    /// connection is opened here and stays open (EF reuses it for every command) until the lock is released.
    /// </summary>
    private async Task<FetchRunResult> WithLockAsync(Func<Task<FetchRunResult>> run, CancellationToken ct)
    {
        await _db.Database.OpenConnectionAsync(ct);
        try
        {
            var got = (await _db.Database
                .SqlQuery<bool>($"SELECT pg_try_advisory_lock({AdvisoryLockKey}) AS \"Value\"").ToListAsync(ct)).Single();
            if (!got)
            {
                _logger.LogDebug("Fetch: another instance holds the lock, skipping");
                return FetchRunResult.None;
            }

            try
            {
                return await run();
            }
            finally
            {
                try
                {
                    await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
                }
                catch (Exception ex)
                {
                    // A broken connection ends the session, and PostgreSQL releases the lock with it.
                    _logger.LogWarning(ex, "Fetch: could not release the advisory lock; it ends with the connection");
                }
            }
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// finished_at stays empty on purpose: the run never finished, and the scheduler then counts the retry wait
    /// from its start, so a crashed slot is retried at once instead of waiting out the failed-run delay.
    /// </summary>
    private async Task FailOrphanRunsAsync(CancellationToken ct)
    {
        var orphans = await _db.FetchRuns
            .Where(r => r.Status == "running")
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.Status, "failed")
                .SetProperty(r => r.ErrorSummary, "Orphaned: the run did not finish (crash or restart)"), ct);
        if (orphans > 0) _logger.LogWarning("Fetch: marked {Count} orphaned run(s) as failed", orphans);
    }

    // ---- the run (steps 1 to 9) -------------------------------------------

    private async Task<FetchRunResult> RunAsync(string slot, CancellationToken ct)
    {
        _db.Database.SetCommandTimeout(TimeSpan.FromSeconds(120));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        // Step 1: the run row. started_at is the database clock; steps 5 and 7 compare against it.
        var startedAt = await DbNowAsync(ct);
        var run = new FetchRun { SlotType = slot, StartedAt = startedAt, Status = "running" };
        _db.FetchRuns.Add(run);
        await _db.SaveChangesAsync(ct);
        var runId = run.Id;
        _db.ChangeTracker.Clear();

        try
        {
            var result = await FetchAndStoreAsync(slot, runId, startedAt, ct);
            _logger.LogInformation(
                "Fetch {Slot} run {RunId}: {Status}, {Companies} companies ({Failed} failed), {Seen} jobs seen, {New} new, {Planned} users planned, in {Ms} ms",
                slot, runId, result.Status, result.Companies, result.CompaniesFailed, result.JobsSeen, result.JobsNew,
                result.UsersPlanned, clock.ElapsedMilliseconds);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutdown. The row stays "running"; recovery F or the next run's orphan check closes it.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fetch {Slot} run {RunId} failed", slot, runId);
            await _db.FetchRuns.Where(r => r.Id == runId).ExecuteUpdateAsync(set => set
                .SetProperty(r => r.Status, "failed")
                .SetProperty(r => r.FinishedAt, DateTimeOffset.UtcNow)
                .SetProperty(r => r.ErrorSummary, Truncate(ex.Message, 2000)), CancellationToken.None);
            await AlertAsync(new($"The {slot} fetch run stopped with an error",
                $"It stopped before it finished: {Truncate(ex.Message, 500)}",
                "It is tried again by itself while the slot is due. If this email comes again, check the backend logs."));
            return new FetchRunResult(slot, "failed", 0, 0, 0, 0, 0);
        }
    }

    private async Task<FetchRunResult> FetchAndStoreAsync(string slot, long runId, DateTimeOffset startedAt, CancellationToken ct)
    {
        // Step 2: companies.
        var companies = await _db.Companies.AsNoTracking()
            .Where(c => c.IsActive && c.AtsType == "greenhouse")
            .OrderBy(c => c.Id)
            .ToListAsync(ct);
        if (companies.Count == 0) _logger.LogWarning("Fetch: there are no active companies");

        // Steps 3 to 6: HTTP in parallel, database work one company at a time.
        int failed = 0, seen = 0;
        var created = 0;
        var failures = new List<string>();
        var startedFailing = new List<string>();
        await foreach (var (company, fetched) in FetchAllAsync(companies, ct))
        {
            var outcome = await StoreCompanyAsync(company, fetched, startedAt, ct);
            seen += outcome.Seen;
            created += outcome.Created;
            if (outcome.Error is not null)
            {
                failed++;
                failures.Add($"{company.Name}: {outcome.Error}");
                if (outcome.StartedFailing)
                    startedFailing.Add($"{company.Name} failed {_options.FailureFlagThreshold} times in a row: {outcome.Error}");
            }
        }

        // Step 8: close the run.
        var status = companies.Count > 0 && failed == companies.Count ? "failed" : failed > 0 ? "partial" : "success";
        var summary = failures.Count == 0 ? null : Truncate(string.Join("; ", failures.Take(5)), 2000);
        await _db.FetchRuns.Where(r => r.Id == runId).ExecuteUpdateAsync(set => set
            .SetProperty(r => r.Status, status)
            .SetProperty(r => r.FinishedAt, DateTimeOffset.UtcNow)
            .SetProperty(r => r.CompaniesTotal, companies.Count)
            .SetProperty(r => r.CompaniesFailed, failed)
            .SetProperty(r => r.JobsSeen, seen)
            .SetProperty(r => r.JobsNew, created)
            .SetProperty(r => r.ErrorSummary, summary), ct);

        // Step 9: plan the slot, only when something was fetched.
        var planned = 0;
        if (status == "failed")
            _logger.LogError("Fetch {Slot}: all {Count} companies failed; the slot is not planned. Admin attention needed", slot, companies.Count);
        else
            planned = await PlanSlotAsync(slot, ct);

        // Tell the admins once, when a problem starts. A run where everything failed says enough on its own.
        if (status == "failed")
            await AlertAsync(new($"All companies failed in the {slot} fetch run",
                $"All {companies.Count} companies failed, so no {slot} alerts go out today unless a later run works.",
                Details: failures.Take(5).Select(f => new NoticeRow(f)).ToList(), DetailsTitle: "Some of the errors"));
        else if (startedFailing.Count > 0)
            await AlertAsync(new(
                startedFailing.Count == 1 ? "A company keeps failing" : $"{startedFailing.Count} companies keep failing",
                $"{(startedFailing.Count == 1 ? "Its" : "Their")} jobs are not updated any more.",
                "Check the board slug in the catalog, or set the company to inactive.",
                startedFailing.Select(f => new NoticeRow(f)).ToList()));

        return new FetchRunResult(slot, status, companies.Count, failed, seen, created, planned);
    }

    /// <summary>
    /// Fetches every company with at most <see cref="FetchOptions.Concurrency"/> in flight and
    /// <see cref="FetchOptions.DelayMs"/> between request starts. Results arrive as they finish.
    /// The DbContext is not used here, because it is not thread-safe.
    /// </summary>
    private async IAsyncEnumerable<(Company Company, JobSourceResult Result)> FetchAllAsync(
        List<Company> companies, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<(Company, JobSourceResult)>();

        // If the caller stops reading early (an error while storing), this stops the requests that are still going.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = stop.Token;

        var producer = Task.Run(async () =>
        {
            try
            {
                using var limit = new SemaphoreSlim(Math.Max(1, _options.Concurrency));
                var tasks = new List<Task>(companies.Count);
                for (var i = 0; i < companies.Count; i++)
                {
                    if (i > 0 && _options.DelayMs > 0) await Task.Delay(_options.DelayMs, token);
                    await limit.WaitAsync(token);
                    var company = companies[i];
                    tasks.Add(Task.Run(async () =>
                    {
                        try
                        {
                            JobSourceResult result;
                            try
                            {
                                result = await _source.GetJobsAsync(company, token);
                            }
                            catch (Exception ex) when (ex is not OperationCanceledException)
                            {
                                result = JobSourceResult.Fail(JobSourceFailure.BadResponse, $"Unexpected error: {ex.Message}");
                            }

                            await channel.Writer.WriteAsync((company, result), token);
                        }
                        finally
                        {
                            limit.Release();
                        }
                    }, token));
                }

                await Task.WhenAll(tasks);
                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                channel.Writer.TryComplete(ex);
            }
        }, token);

        try
        {
            await foreach (var item in channel.Reader.ReadAllAsync(ct))
                yield return item;
        }
        finally
        {
            stop.Cancel();
            try { await producer; } catch (OperationCanceledException) { /* stopped on purpose */ }
        }
    }

    /// <param name="StartedFailing">This failure made the company reach FailureFlagThreshold failures in a row.</param>
    private sealed record CompanyOutcome(int Seen, int Created, string? Error, bool StartedFailing = false);

    private async Task AlertAsync(AdminProblem problem)
    {
        // Not cancelled with the run: the alert is short, and a shutdown should not swallow it.
        if (_alerts is not null) await _alerts.SendAsync(problem, CancellationToken.None);
    }

    /// <summary>Steps 4 to 6 for one company. A failure here is recorded on the company and never stops the run.</summary>
    private async Task<CompanyOutcome> StoreCompanyAsync(Company company, JobSourceResult fetched, DateTimeOffset runStartedAt, CancellationToken ct)
    {
        string? error = fetched.IsSuccess ? null : fetched.Error ?? fetched.Failure.ToString();
        var seen = 0;
        var created = 0;
        var startedFailing = false;

        if (fetched.IsSuccess)
        {
            try
            {
                var jobs = fetched.Jobs.GroupBy(j => j.ExternalId).Select(g => g.First()).ToList();
                seen = jobs.Count;

                // On a company's first fetch a job without any date has an unknown age, so it is left out
                // rather than risk sending a whole old board as new jobs.
                if (company.LastFetchedAt is null)
                    jobs = jobs.Where(j => j.PostedAt is not null).ToList();

                foreach (var batch in jobs.Chunk(Math.Max(1, _options.UpsertBatchSize)))
                    created += await StoreBatchAsync(company.Id, batch, ct);

                // Step 5: only now that this company's fetch worked, so an outage never deactivates real jobs.
                await _db.Jobs
                    .Where(j => j.CompanyId == company.Id && j.IsActive && j.LastSeenAt < runStartedAt)
                    .ExecuteUpdateAsync(set => set.SetProperty(j => j.IsActive, false), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Fetch: storing jobs for {Company} failed", company.Name);
                error = $"Could not store jobs: {ex.Message}";
            }
        }

        // Step 6: the company's health.
        if (error is null)
        {
            await _db.Companies.Where(c => c.Id == company.Id).ExecuteUpdateAsync(set => set
                .SetProperty(c => c.LastFetchedAt, DateTimeOffset.UtcNow)
                .SetProperty(c => c.LastFetchStatus, "ok")
                .SetProperty(c => c.LastError, (string?)null)
                .SetProperty(c => c.ConsecutiveFailures, (short)0)
                .SetProperty(c => c.UpdatedAt, DateTimeOffset.UtcNow), ct);
        }
        else
        {
            var message = Truncate(error, 500);
            await _db.Companies.Where(c => c.Id == company.Id).ExecuteUpdateAsync(set => set
                .SetProperty(c => c.LastFetchStatus, "failed")
                .SetProperty(c => c.LastError, message)
                .SetProperty(c => c.ConsecutiveFailures, c => (short)(c.ConsecutiveFailures + 1))
                .SetProperty(c => c.UpdatedAt, DateTimeOffset.UtcNow), ct);

            var failures = company.ConsecutiveFailures + 1;
            startedFailing = failures == _options.FailureFlagThreshold; // exactly at the limit, so it is said once
            if (failures >= _options.FailureFlagThreshold)
                _logger.LogWarning("Fetch: {Company} has failed {Count} times in a row and needs admin review ({Error})",
                    company.Name, failures, message);
            else
                _logger.LogInformation("Fetch: {Company} failed: {Error}", company.Name, message);
        }

        return new CompanyOutcome(seen, created, error, startedFailing);
    }

    /// <summary>
    /// Steps 4 and 7 for one batch, in one transaction, so a job is never stored without its role matches: an existing
    /// job is not matched again, so a run that stopped in between would hide it for ever. New jobs are matched, and
    /// known ones whose title changed. Returns how many jobs are new.
    /// </summary>
    private async Task<int> StoreBatchAsync(int companyId, FetchedJob[] batch, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var externalIds = batch.Select(j => j.ExternalId).ToList();
        var titles = batch.ToDictionary(j => j.ExternalId, j => j.Title);
        var stored = await _db.Jobs.AsNoTracking()
            .Where(j => j.CompanyId == companyId && externalIds.Contains(j.ExternalId))
            .Select(j => new { j.Id, j.ExternalId, j.Title }).ToListAsync(ct);
        var retitled = stored.Where(j => titles[j.ExternalId] != j.Title).Select(j => j.Id).ToList();

        var inserted = await UpsertAsync(companyId, batch, ct);
        if (retitled.Count > 0)
            await _db.JobRoleMatches.Where(m => retitled.Contains(m.JobId)).ExecuteDeleteAsync(ct);
        // By id, not by first_seen_at, because a job posted long ago is stored with its old first_seen_at.
        if (inserted.Count + retitled.Count > 0)
            await JobRoleMatcher.MatchJobsAsync(_db, [.. inserted, .. retitled], ct);

        await tx.CommitAsync(ct);
        return inserted.Count;
    }

    /// <summary>
    /// Step 4: inserts new jobs and refreshes known ones. Returns the ids of the rows that were inserted.
    /// </summary>
    /// <remarks>
    /// "New" for the prepare worker means first_seen_at is recent. A job that was posted more than
    /// <see cref="FetchOptions.FirstFetchHours"/> ago is stored as already old: its first_seen_at is its posted
    /// time. Otherwise adding a company, or a company's second fetch after the first one kept only the last day,
    /// would make its whole old board look new and be emailed.
    /// </remarks>
    private async Task<List<long>> UpsertAsync(int companyId, FetchedJob[] batch, CancellationToken ct)
    {
        var externalIds = batch.Select(j => j.ExternalId).ToArray();
        var titles = batch.Select(j => j.Title).ToArray();
        var locations = batch.Select(j => j.Location).ToArray();
        var modes = batch.Select(j => j.WorkMode).ToArray();
        // As text, because unnest would flatten an array of arrays.
        var countries = batch.Select(j => string.Join(',', RemoteRegions.For(j.WorkMode, j.Location, j.Title))).ToArray();
        var departments = batch.Select(j => j.Department).ToArray();
        var urls = batch.Select(j => j.Url).ToArray();
        var descriptions = batch.Select(j => j.DescriptionText).ToArray();
        // Npgsql accepts only UTC offsets for timestamptz.
        var posted = batch.Select(j => j.PostedAt?.ToUniversalTime()).ToArray();

        var oldAfterHours = (double)_options.FirstFetchHours;

        // xmax = 0 is true for a row that was inserted and false for one that was updated by ON CONFLICT.
        var rows = await _db.Database.SqlQuery<UpsertedJob>($"""
            INSERT INTO jobs (company_id, external_id, title, location, work_mode, remote_countries, department, url,
                              description_text, posted_at, first_seen_at, last_seen_at, is_active)
            SELECT {companyId}, x.external_id, x.title, x.location, x.work_mode, string_to_array(x.remote_countries, ','), x.department, x.url,
                   x.description_text, x.posted_at,
                   CASE WHEN x.posted_at < now() - ({oldAfterHours} * interval '1 hour') THEN x.posted_at ELSE now() END,
                   now(), true
            FROM unnest({externalIds}, {titles}, {locations}, {modes}, {countries}, {departments}, {urls}, {descriptions}, {posted})
                 AS x(external_id, title, location, work_mode, remote_countries, department, url, description_text, posted_at)
            ON CONFLICT (company_id, external_id) DO UPDATE
              SET last_seen_at = now(), is_active = true, title = EXCLUDED.title, location = EXCLUDED.location,
                  work_mode = EXCLUDED.work_mode, remote_countries = EXCLUDED.remote_countries, department = EXCLUDED.department, url = EXCLUDED.url,
                  description_text = EXCLUDED.description_text
            RETURNING id AS "Id", (xmax = 0) AS "Inserted"
            """).ToListAsync(ct);

        return rows.Where(r => r.Inserted).Select(r => r.Id).ToList();
    }

    private sealed record UpsertedJob(long Id, bool Inserted);

    /// <summary>
    /// Step 9: idle or failed schedule rows of this slot become pending, due at the user's chosen local time,
    /// or now if that time has passed. "Today" is the user's own date, from users.timezone.
    /// </summary>
    private async Task<int> PlanSlotAsync(string slot, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notification_schedule ns
            SET status = 'pending',
                next_run_at = GREATEST(now(), ((now() AT TIME ZONE u.timezone)::date + ns.local_time) AT TIME ZONE u.timezone),
                attempts = 0, locked_at = NULL, updated_at = now()
            FROM users u
            WHERE u.id = ns.user_id
              AND ns.slot_type = {slot} AND ns.is_enabled
              AND ns.status IN ('idle', 'failed')
              AND u.is_active AND u.alerts_enabled AND u.onboarding_completed AND u.unsubscribed_at IS NULL
            """, ct);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
