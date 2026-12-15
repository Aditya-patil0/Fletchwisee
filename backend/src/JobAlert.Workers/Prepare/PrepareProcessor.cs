using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Prepare;

/// <param name="Claimed">Schedule rows taken from Queue 1.</param>
/// <param name="Prepared">Emails added to Queue 2.</param>
/// <param name="NoJobs">Rows without any new matching job that got no email (only when <c>Prepare:SendWhenNoJobs</c> is off).</param>
/// <param name="Empty">Emails prepared without any job, to tell the user there was none. Counted in <c>Prepared</c> too.</param>
/// <param name="Inactive">Rows of users who are disabled, unsubscribed or have paused alerts.</param>
/// <param name="Duplicates">Rows whose email for this slot and day already existed.</param>
/// <param name="Errors">Rows that failed, and will be retried or were given up.</param>
public sealed record PrepareBatchResult(int Claimed, int Prepared, int NoJobs, int Inactive, int Duplicates, int Errors, int Empty = 0);

/// <summary>
/// The work of W2: claim a batch of due schedule rows (Queue 1), match jobs to their users and add the emails
/// to the outbox (Queue 2). Scoped: <see cref="PrepareWorker"/> uses one instance for all batches of a run.
/// </summary>
/// <remarks>
/// All database access is EF Core LINQ. Each query loads what the whole batch needs, so the number of queries
/// does not grow with the number of users. Jobs are matched in memory, against the short list of recent jobs,
/// which is kept from one batch to the next.
/// If a batch fails, its rows are tried one by one, so one bad row cannot hold up the others.
/// </remarks>
public sealed class PrepareProcessor
{
    /// <summary>Used when a user's timezone is not a known one. The same as the default of users.timezone.</summary>
    private const string FallbackTimezone = "Asia/Kolkata";

    private readonly AppDbContext _db;
    private readonly PrepareOptions _options;
    private readonly ILogger<PrepareProcessor> _logger;

    private List<RecentJob> _recentJobs = [];
    /// <summary>The database's time just before <see cref="_recentJobs"/> was loaded.</summary>
    private DateTimeOffset _recentJobsAt = DateTimeOffset.MinValue;

    public PrepareProcessor(AppDbContext db, IOptions<PrepareOptions> options, ILogger<PrepareProcessor> logger)
    {
        _db = db;
        _options = options.Value;
        _logger = logger;
    }

    private sealed record ClaimedSlot(
        long Id, Guid UserId, short Attempts, DateTimeOffset NextRunAt, DateTimeOffset LockedAt);

    /// <summary>A claimed row with the user's plan and filters.</summary>
    private sealed record DueSlot(
        long Id, Guid UserId, string SlotType, DateTimeOffset NextRunAt, DateTimeOffset LockedAt, string Timezone,
        string PlanCode, short? MaxJobs, string[]? WorkModes, string[]? Locations, string[]? ExcludedWords, string Country);

    private sealed record RecentJob(
        long Id, string Title, string? Location, string WorkMode, string[] RemoteCountries, DateTimeOffset FirstSeenAt,
        short CompanyTypeId, List<int> RoleIds);

    public async Task<PrepareBatchResult> ProcessBatchAsync(CancellationToken ct)
    {
        var claimed = await ClaimAsync(ct);
        var total = new PrepareBatchResult(claimed.Count, 0, 0, 0, 0, 0);
        if (claimed.Count == 0) return total;

        try
        {
            await RefreshRecentJobsAsync(claimed, ct);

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
        catch
        {
            // Host shutdown, or the recent jobs could not be loaded. Neither is the fault of a row.
            await GiveBackAsync(claimed);
            throw;
        }
    }

    /// <summary>Takes up to BatchSize due rows. Safe with several workers: each row goes to only one of them.</summary>
    private async Task<List<ClaimedSlot>> ClaimAsync(CancellationToken ct)
    {
        while (true)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            var ids = await _db.NotificationSchedules
                .Where(s => s.Status == "pending" && s.NextRunAt <= DateTimeOffset.UtcNow)
                .OrderBy(s => s.NextRunAt)
                .Take(_options.BatchSize)
                .Select(s => s.Id)
                .ToListAsync(ct);
            if (ids.Count == 0) return [];

            // Another worker may have read the same ids. The update locks each row and checks the status
            // again, so the worker that comes second skips the rows that are already taken.
            var updated = await _db.NotificationSchedules
                .Where(s => ids.Contains(s.Id) && s.Status == "pending" && s.NextRunAt <= DateTimeOffset.UtcNow)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Status, "processing")
                    .SetProperty(s => s.LockedAt, DateTimeOffset.UtcNow)
                    .SetProperty(s => s.Attempts, s => (short)(s.Attempts + 1))
                    .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);
            if (updated == 0) continue; // all of them were taken, so look for the next ones

            // UtcNow becomes now() in SQL, which is the start of the transaction. It stays the same until the
            // commit, so it finds exactly the rows this transaction updated.
            var claimed = await _db.NotificationSchedules
                .Where(s => ids.Contains(s.Id) && s.Status == "processing" && s.LockedAt == DateTimeOffset.UtcNow)
                .Select(s => new ClaimedSlot(s.Id, s.UserId, s.Attempts, s.NextRunAt!.Value, s.LockedAt!.Value))
                .ToListAsync(ct);
            // Only possible if two workers started in the same microsecond. Rolls back; the next run tries again.
            if (claimed.Count != updated)
                throw new InvalidOperationException($"Claimed {updated} schedule rows but found {claimed.Count}");

            await tx.CommitAsync(ct);
            return claimed;
        }
    }

    /// <summary>
    /// Loads the recent jobs, unless the list of an earlier batch is still good. W1 stores its jobs before it plans
    /// a slot, and never plans one for an earlier time. So if all these rows were due before the list was loaded,
    /// it has the jobs they were planned for.
    /// </summary>
    private async Task RefreshRecentJobsAsync(List<ClaimedSlot> claimed, CancellationToken ct)
    {
        if (claimed.Max(s => s.NextRunAt) <= _recentJobsAt) return;
        _recentJobs = await LoadRecentJobsAsync(ct);
        _recentJobsAt = claimed[0].LockedAt;
    }

    /// <summary>
    /// The active jobs of the last CutoffHours that match a role, newest first. Without the long description. Jobs of a
    /// company that an admin switched off are left out: they are not fetched any more, so they may be closed by now.
    /// </summary>
    private Task<List<RecentJob>> LoadRecentJobsAsync(CancellationToken ct) =>
        (from job in _db.Jobs.AsNoTracking()
         join company in _db.Companies on job.CompanyId equals company.Id
         where job.IsActive && company.IsActive && job.FirstSeenAt > DateTimeOffset.UtcNow.AddHours(-_options.CutoffHours)
               && _db.JobRoleMatches.Any(r => r.JobId == job.Id)
         orderby job.FirstSeenAt descending, job.Id descending
         select new RecentJob(
             job.Id, job.Title, job.Location, job.WorkMode, job.RemoteCountries, job.FirstSeenAt, company.CompanyTypeId,
             _db.JobRoleMatches.Where(r => r.JobId == job.Id).Select(r => r.RoleId).ToList()))
        .ToListAsync(ct);

    private async Task<PrepareBatchResult> ProcessRoundAsync(
        List<ClaimedSlot> slots, PrepareBatchResult total, CancellationToken ct)
    {
        // A single row goes straight to the loop below, so that it is not tried twice.
        if (slots.Count > 1)
        {
            try
            {
                return await PrepareSlotsAsync(slots, total, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Prepare: a batch of {Count} failed, trying its rows one by one", slots.Count);
            }
        }

        // Nothing of the failed batch was saved. Find the bad row by trying each on its own.
        foreach (var slot in slots)
        {
            try
            {
                total = await PrepareSlotsAsync([slot], total, ct);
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

    /// <summary>
    /// Matches jobs for these claimed rows, then saves the emails with their jobs and sets the rows back to
    /// idle, in one transaction. The rows must belong to different users. Returns the total with them added.
    /// </summary>
    private async Task<PrepareBatchResult> PrepareSlotsAsync(
        List<ClaimedSlot> slots, PrepareBatchResult total, CancellationToken ct)
    {
        var slotIds = slots.Select(s => s.Id).ToList();
        var due = await LoadDueSlotsAsync(slotIds, ct);
        var userIds = due.Select(s => s.UserId).ToList();

        var roles = (await _db.UserRoles.AsNoTracking().Where(r => userIds.Contains(r.UserId)).ToListAsync(ct))
            .ToLookup(r => r.UserId, r => r.RoleId);
        var companyTypes = (await _db.UserCompanyTypes.AsNoTracking().Where(t => userIds.Contains(t.UserId)).ToListAsync(ct))
            .ToLookup(t => t.UserId, t => t.CompanyTypeId);
        var delivered = await LoadDeliveredAsync(userIds, ct);

        var emails = new List<(EmailDelivery Email, List<RecentJob> Jobs)>();
        foreach (var slot in due)
        {
            var matches = Match(
                slot, _recentJobs, roles[slot.UserId].ToHashSet(), companyTypes[slot.UserId].ToHashSet(),
                delivered[slot.UserId].ToHashSet());
            if (matches.Count == 0 && !_options.SendWhenNoJobs) continue;

            var included = matches.Take(slot.MaxJobs ?? int.MaxValue).ToList();
            emails.Add((new EmailDelivery
            {
                UserId = slot.UserId,
                ScheduleId = slot.Id,
                SlotType = slot.SlotType,
                LocalDate = LocalDate(slot),
                PlanCode = slot.PlanCode,
                JobCount = (short)included.Count,
                TotalMatches = (short)Math.Min(matches.Count, short.MaxValue),
                Status = "ready",
                NextAttemptAt = slot.LockedAt, // the database's time of the claim, so it is due at once
            }, included));
        }

        var matched = emails.Count;
        var existing = await LoadExistingEmailsAsync(emails.Select(e => e.Email).ToList(), ct);
        emails.RemoveAll(e => existing.Contains((e.Email.UserId, e.Email.SlotType, e.Email.LocalDate)));

        await SaveAsync(slotIds, emails, ct);
        return total with
        {
            Prepared = total.Prepared + emails.Count,
            Empty = total.Empty + emails.Count(e => e.Email.JobCount == 0),
            NoJobs = total.NoJobs + due.Count - matched,
            Inactive = total.Inactive + slots.Count - due.Count,
            Duplicates = total.Duplicates + matched - emails.Count,
        };
    }

    /// <summary>Leaves out the rows of users who are disabled, unsubscribed or have paused alerts.</summary>
    private Task<List<DueSlot>> LoadDueSlotsAsync(List<long> slotIds, CancellationToken ct) =>
        (from slot in _db.NotificationSchedules.AsNoTracking()
         join user in _db.Users on slot.UserId equals user.Id
         join plan in _db.Plans on user.PlanId equals plan.Id
         join p in _db.UserPreferences on user.Id equals p.UserId into preferences
         from preference in preferences.DefaultIfEmpty()
         where slotIds.Contains(slot.Id) && slot.Status == "processing"
               && user.IsActive && user.AlertsEnabled && user.UnsubscribedAt == null
         select new DueSlot(
             slot.Id, user.Id, slot.SlotType, slot.NextRunAt!.Value, slot.LockedAt!.Value, user.Timezone,
             plan.Code, plan.MaxJobsPerEmail,
             preference.WorkModes, preference.PreferredLocations, preference.ExcludedKeywords,
             user.PhoneCountry ?? RemoteRegions.DefaultCountry))
        .ToListAsync(ct);

    /// <summary>
    /// Which of the recent jobs each user already got. Only looks at recent emails, so a long history does not
    /// slow it down: an email older than the oldest of these jobs cannot contain any of them.
    /// </summary>
    private async Task<ILookup<Guid, long>> LoadDeliveredAsync(List<Guid> userIds, CancellationToken ct)
    {
        if (_recentJobs.Count == 0) return Array.Empty<Guid>().ToLookup(id => id, _ => 0L);

        var oldest = _recentJobs[^1].FirstSeenAt; // newest first
        var delivered = await (
            from email in _db.EmailDeliveries.AsNoTracking()
            join job in _db.UserJobDeliveries on email.Id equals job.DeliveryId
            where userIds.Contains(email.UserId) && email.QueuedAt >= oldest
            select new { job.UserId, job.JobId })
            .ToListAsync(ct);
        return delivered.ToLookup(d => d.UserId, d => d.JobId);
    }

    /// <summary>
    /// The jobs for one user, newest first, without those the user already got. An empty filter means no filter, but a
    /// remote job must be open to the user's country, or name one of their cities. The dashboard uses the same rules.
    /// </summary>
    private static List<RecentJob> Match(
        DueSlot slot, List<RecentJob> recentJobs, HashSet<int> roleIds, HashSet<short> companyTypeIds, HashSet<long> delivered)
    {
        var workModes = slot.WorkModes ?? [];
        // "Pune, Maharashtra" is matched as "Pune", because job boards write "Pune, India".
        var cities = NotBlank((slot.Locations ?? []).Select(l => l.Split(',')[0]));
        var excludedWords = NotBlank(slot.ExcludedWords ?? []);

        return recentJobs
            .Where(job => !delivered.Contains(job.Id)
                && companyTypeIds.Contains(job.CompanyTypeId)
                && job.RoleIds.Any(roleIds.Contains)
                && (workModes.Length == 0 || workModes.Contains(job.WorkMode))
                && ((job.WorkMode == "remote" ? IsOpenTo(slot.Country, job) : cities.Count == 0) || ContainsAny(job.Location, cities))
                && !ContainsAny(job.Title, excludedWords))
            .ToList();
    }

    private static bool IsOpenTo(string country, RecentJob job) =>
        job.RemoteCountries.Length == 0 || job.RemoteCountries.Contains(country);

    private static List<string> NotBlank(IEnumerable<string> values) =>
        values.Select(v => v.Trim()).Where(v => v.Length > 0).ToList();

    private static bool ContainsAny(string? text, List<string> words) =>
        text is not null && words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The user's day the slot was planned for, even if it runs just after midnight.</summary>
    private DateOnly LocalDate(DueSlot slot)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(slot.Timezone, out var timezone))
        {
            _logger.LogWarning(
                "Prepare: user {UserId} has the unknown timezone {Timezone}, using {Fallback}",
                slot.UserId, slot.Timezone, FallbackTimezone);
            timezone = TimeZoneInfo.FindSystemTimeZoneById(FallbackTimezone);
        }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(slot.NextRunAt, timezone).DateTime);
    }

    /// <summary>Which of these emails were already prepared, by their unique key.</summary>
    private async Task<HashSet<(Guid, string, DateOnly)>> LoadExistingEmailsAsync(List<EmailDelivery> emails, CancellationToken ct)
    {
        var userIds = emails.Select(e => e.UserId).ToList();
        var slotTypes = emails.Select(e => e.SlotType).Distinct().ToList();
        var dates = emails.Select(e => e.LocalDate).Distinct().ToList();
        var existing = await _db.EmailDeliveries.AsNoTracking()
            .Where(e => userIds.Contains(e.UserId) && slotTypes.Contains(e.SlotType) && dates.Contains(e.LocalDate))
            .Select(e => new { e.UserId, e.SlotType, e.LocalDate })
            .ToListAsync(ct);
        return existing.Select(e => (e.UserId, e.SlotType, e.LocalDate)).ToHashSet();
    }

    private async Task SaveAsync(List<long> slotIds, List<(EmailDelivery Email, List<RecentJob> Jobs)> emails, CancellationToken ct)
    {
        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            _db.EmailDeliveries.AddRange(emails.Select(e => e.Email));
            await _db.SaveChangesAsync(ct); // gives the emails their ids

            _db.UserJobDeliveries.AddRange(emails.SelectMany(e => e.Jobs.Select((job, index) => new UserJobDelivery
            {
                UserId = e.Email.UserId,
                JobId = job.Id,
                DeliveryId = e.Email.Id,
                Position = (short)(index + 1),
            })));
            await _db.SaveChangesAsync(ct);

            await _db.NotificationSchedules
                .Where(s => slotIds.Contains(s.Id) && s.Status == "processing")
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Status, "idle")
                    .SetProperty(s => s.NextRunAt, (DateTimeOffset?)null)
                    .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                    .SetProperty(s => s.LastError, (string?)null)
                    .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

            await tx.CommitAsync(ct);
        }
        finally
        {
            // After a failure, the next SaveChanges must not try to insert these again.
            _db.ChangeTracker.Clear();
        }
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

    /// <summary>Gives the unfinished rows and their attempt back, so the next run or start continues with them.</summary>
    private async Task GiveBackAsync(List<ClaimedSlot> claimed)
    {
        var ids = claimed.Select(s => s.Id).ToList();
        try
        {
            await _db.NotificationSchedules
                .Where(s => ids.Contains(s.Id) && s.Status == "processing")
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Status, "pending")
                    .SetProperty(s => s.LockedAt, (DateTimeOffset?)null)
                    .SetProperty(s => s.Attempts, s => (short)(s.Attempts - 1))
                    .SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Prepare: could not give {Count} schedule rows back; recovery will repair them", ids.Count);
        }
    }
}
