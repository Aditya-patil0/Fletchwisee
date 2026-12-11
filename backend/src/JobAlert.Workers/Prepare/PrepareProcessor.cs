using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Prepare;

/// <param name="Claimed">Schedule rows taken from Queue 1.</param>
/// <param name="Prepared">Emails added to Queue 2.</param>
/// <param name="NoJobs">Rows without any new matching job, so no email.</param>
/// <param name="Inactive">Rows of users who are disabled, unsubscribed or have paused alerts.</param>
/// <param name="Duplicates">Rows whose email for this slot and day already existed.</param>
/// <param name="Errors">Rows that failed, and will be retried or were given up.</param>
public sealed record PrepareBatchResult(int Claimed, int Prepared, int NoJobs, int Inactive, int Duplicates, int Errors);

/// <summary>
/// One W2 run: claim a batch of due schedule rows (Queue 1), match jobs to their users and add the emails
/// to the outbox (Queue 2). Scoped, because it uses the DbContext. <see cref="PrepareWorker"/> only owns the timer.
/// </summary>
/// <remarks>
/// The whole batch is one SQL statement (<see cref="PrepareSlotsAsync"/>), so 50 users cost one round trip
/// instead of several each, and no job is loaded into memory. If that statement fails, the rows are tried
/// one by one, so one bad row cannot hold up the others.
/// </remarks>
public sealed class PrepareProcessor
{
    private readonly AppDbContext _db;
    private readonly PrepareOptions _options;
    private readonly ILogger<PrepareProcessor> _logger;

    public PrepareProcessor(AppDbContext db, IOptions<PrepareOptions> options, ILogger<PrepareProcessor> logger)
    {
        _db = db;
        _options = options.Value;
        _logger = logger;
    }

    private sealed record ClaimedSlot(long Id, Guid UserId, short Attempts);

    private sealed record SlotCounts(int Prepared, int NoJobs, int Inactive, int Duplicates);

    public async Task<PrepareBatchResult> ProcessBatchAsync(CancellationToken ct)
    {
        var claimed = await ClaimAsync(ct);
        var total = new PrepareBatchResult(claimed.Count, 0, 0, 0, 0, 0);
        try
        {
            // Two slots of one user would match the same jobs, so a user's second slot goes in a second
            // round, which sees what the first one delivered. Almost always there is only one round.
            var rounds = claimed
                .GroupBy(s => s.UserId)
                .SelectMany(slots => slots.OrderBy(s => s.Id).Select((slot, round) => (slot, round)))
                .GroupBy(x => x.round, x => x.slot);
            foreach (var round in rounds)
                total = await ProcessRoundAsync(round.ToList(), total, ct);
            return total;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await GiveBackAsync(claimed);
            throw;
        }
    }

    private Task<List<ClaimedSlot>> ClaimAsync(CancellationToken ct) =>
        _db.Database.SqlQuery<ClaimedSlot>($"""
            UPDATE notification_schedule
            SET status = 'processing', locked_at = now(), attempts = attempts + 1, updated_at = now()
            WHERE id IN (SELECT id FROM notification_schedule
                         WHERE status = 'pending' AND next_run_at <= now()
                         ORDER BY next_run_at LIMIT {_options.BatchSize} FOR UPDATE SKIP LOCKED)
            RETURNING id, user_id, attempts
            """).ToListAsync(ct);

    private async Task<PrepareBatchResult> ProcessRoundAsync(
        List<ClaimedSlot> slots, PrepareBatchResult total, CancellationToken ct)
    {
        try
        {
            return Add(total, await PrepareSlotsAsync([.. slots.Select(s => s.Id)], ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (slots.Count > 1)
                _logger.LogWarning(ex, "Prepare: a batch of {Count} failed, trying its rows one by one", slots.Count);
        }

        // Nothing of the failed statement was saved. Find the bad row by trying each on its own.
        foreach (var slot in slots)
        {
            try
            {
                total = Add(total, await PrepareSlotsAsync([slot.Id], ct));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Prepare: schedule {ScheduleId} failed on attempt {Attempt}", slot.Id, slot.Attempts);
                await RetryOrFailAsync(slot, $"{ex.GetType().Name}: {ex.Message}");
                total = total with { Errors = total.Errors + 1 };
            }
        }
        return total;
    }

    private static PrepareBatchResult Add(PrepareBatchResult total, SlotCounts counts) => total with
    {
        Prepared = total.Prepared + counts.Prepared,
        NoJobs = total.NoJobs + counts.NoJobs,
        Inactive = total.Inactive + counts.Inactive,
        Duplicates = total.Duplicates + counts.Duplicates,
    };

    /// <summary>
    /// Matches jobs for these claimed rows, inserts the emails with their jobs, and sets the rows back to idle.
    /// One statement, so it is also one transaction: either all of it is saved or nothing. The rows must
    /// belong to different users.
    /// </summary>
    /// <remarks>
    /// How each part stays fast:
    /// <list type="bullet">
    /// <item>cutoff: looks only at emails of the last CutoffHours, so a long history does not slow it down.</item>
    /// <item>recent: reads the jobs of the last CutoffHours once for the whole batch, through the index
    /// (is_active, first_seen_at). Without it PostgreSQL reads every job ever stored for each user's roles.</item>
    /// <item>matches: compares each user with that short list. Roles are compared as arrays, so a job that
    /// matches several roles appears once, without a DISTINCT.</item>
    /// <item>total: counted in the same pass as the plan limit.</item>
    /// </list>
    /// </remarks>
    private async Task<SlotCounts> PrepareSlotsAsync(long[] scheduleIds, CancellationToken ct)
    {
        var rows = await _db.Database.SqlQuery<SlotCounts>($"""
            WITH due AS (
                SELECT s.id AS schedule_id, s.user_id, s.slot_type,
                       -- The day the slot was planned for, even if it runs just after midnight.
                       (s.next_run_at AT TIME ZONE u.timezone)::date AS local_date,
                       p.code AS plan_code, p.max_jobs_per_email AS max_jobs,
                       ARRAY(SELECT role_id FROM user_roles WHERE user_id = s.user_id) AS role_ids,
                       ARRAY(SELECT company_type_id FROM user_company_types WHERE user_id = s.user_id) AS company_type_ids,
                       COALESCE(up.work_modes, ARRAY[]::text[]) AS work_modes,
                       -- "Pune, Maharashtra" is matched as "pune", because job boards write "Pune, India".
                       ARRAY(SELECT lower(trim(split_part(x, ',', 1))) FROM unnest(up.preferred_locations) x
                             WHERE trim(split_part(x, ',', 1)) <> '') AS locations,
                       ARRAY(SELECT lower(trim(x)) FROM unnest(up.excluded_keywords) x WHERE trim(x) <> '') AS excluded,
                       GREATEST(now() - make_interval(hours => {_options.CutoffHours}),
                                (SELECT max(j.first_seen_at)
                                 FROM email_deliveries e
                                 JOIN user_job_deliveries d ON d.delivery_id = e.id
                                 JOIN jobs j ON j.id = d.job_id
                                 WHERE e.user_id = s.user_id
                                   AND e.queued_at > now() - make_interval(hours => {_options.CutoffHours}))) AS cutoff
                FROM notification_schedule s
                JOIN users u ON u.id = s.user_id
                JOIN plans p ON p.id = u.plan_id
                LEFT JOIN user_preferences up ON up.user_id = s.user_id
                WHERE s.id = ANY({scheduleIds}) AND s.status = 'processing'
                  AND u.is_active AND u.alerts_enabled AND u.unsubscribed_at IS NULL
            ),
            recent AS MATERIALIZED (
                SELECT j.id, j.first_seen_at, j.work_mode, c.company_type_id,
                       lower(j.title) AS title, lower(j.location) AS location,
                       ARRAY(SELECT role_id FROM job_roles WHERE job_id = j.id) AS role_ids
                FROM jobs j
                JOIN companies c ON c.id = j.company_id
                WHERE j.is_active AND j.first_seen_at > now() - make_interval(hours => {_options.CutoffHours})
            ),
            matches AS (
                SELECT due.schedule_id, due.user_id, m.job_id, m.position, m.total
                FROM due
                CROSS JOIN LATERAL (
                    SELECT j.id AS job_id,
                           row_number() OVER (ORDER BY j.first_seen_at DESC, j.id DESC) AS position,
                           count(*) OVER () AS total
                    FROM recent j
                    WHERE j.first_seen_at > due.cutoff
                      AND j.role_ids && due.role_ids
                      AND j.company_type_id = ANY(due.company_type_ids)
                      AND NOT EXISTS (SELECT 1 FROM user_job_deliveries d
                                      WHERE d.user_id = due.user_id AND d.job_id = j.id)
                      -- Optional filters: an empty list means no filter.
                      AND (cardinality(due.work_modes) = 0 OR j.work_mode = ANY(due.work_modes))
                      AND (cardinality(due.locations) = 0 OR j.work_mode = 'remote'
                           OR EXISTS (SELECT 1 FROM unnest(due.locations) l WHERE strpos(j.location, l) > 0))
                      AND NOT EXISTS (SELECT 1 FROM unnest(due.excluded) k WHERE strpos(j.title, k) > 0)
                ) m
                WHERE due.max_jobs IS NULL OR m.position <= due.max_jobs
            ),
            emails AS (
                INSERT INTO email_deliveries
                    (user_id, schedule_id, slot_type, local_date, plan_code, job_count, total_matches, status, next_attempt_at)
                SELECT due.user_id, due.schedule_id, due.slot_type, due.local_date, due.plan_code,
                       m.job_count, m.total, 'ready', now()
                FROM due
                JOIN (SELECT schedule_id, count(*) AS job_count, max(total) AS total
                      FROM matches GROUP BY schedule_id) m ON m.schedule_id = due.schedule_id
                -- Already prepared for this slot and day: keep that email.
                ON CONFLICT (user_id, slot_type, local_date) DO NOTHING
                RETURNING id, schedule_id
            ),
            email_jobs AS (
                INSERT INTO user_job_deliveries (user_id, job_id, delivery_id, position)
                SELECT m.user_id, m.job_id, e.id, m.position
                FROM matches m JOIN emails e ON e.schedule_id = m.schedule_id
            ),
            finished AS (
                UPDATE notification_schedule
                SET status = 'idle', next_run_at = NULL, locked_at = NULL, last_error = NULL, updated_at = now()
                WHERE id = ANY({scheduleIds}) AND status = 'processing'
            ),
            counts AS (
                SELECT (SELECT count(*) FROM due)::int AS due,
                       (SELECT count(DISTINCT schedule_id) FROM matches)::int AS matched,
                       (SELECT count(*) FROM emails)::int AS prepared
            )
            SELECT prepared, due - matched AS no_jobs, {scheduleIds.Length} - due AS inactive,
                   matched - prepared AS duplicates
            FROM counts
            """).ToListAsync(ct);
        return rows[0];
    }

    /// <summary>Puts a failed row back with a delay, or gives up after MaxAttempts. W1 plans it again next time.</summary>
    private async Task RetryOrFailAsync(ClaimedSlot slot, string error)
    {
        var giveUp = slot.Attempts >= _options.MaxAttempts;
        var minutes = Backoff.MinutesFor(_options.BackoffMinutes, slot.Attempts);
        try
        {
            await _db.NotificationSchedules
                .Where(s => s.Id == slot.Id && s.Status == "processing")
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Status, giveUp ? "failed" : "pending")
                    .SetProperty(s => s.NextRunAt, s => giveUp ? s.NextRunAt : DateTimeOffset.UtcNow.AddMinutes(minutes))
                    .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                    .SetProperty(s => s.LastError, error)
                    .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Prepare: could not record the error of schedule {ScheduleId}; recovery will repair it", slot.Id);
        }
    }

    /// <summary>Host shutdown: gives the unfinished rows and their attempt back, so the next start continues at once.</summary>
    private async Task GiveBackAsync(List<ClaimedSlot> claimed)
    {
        var ids = claimed.Select(s => s.Id).ToArray();
        await _db.NotificationSchedules
            .Where(s => ids.Contains(s.Id) && s.Status == "processing")
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, "pending")
                .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                .SetProperty(s => s.Attempts, s => (short)(s.Attempts - 1))
                .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), CancellationToken.None);
    }
}
