using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>One day, in Fetch:TimeZone. Emails sent by time of day (and on demand), the jobs first seen that day, and the money taken.</summary>
/// <param name="SignedUp">Users who made their account that day.</param>
public record InsightsDay(
    DateOnly Date, int SentMorning, int SentAfternoon, int SentEvening, int SentOnDemand, int JobsNew, int JobsMatched, long RevenuePaise,
    int SignedUp = 0);

/// <summary>The newest fetch run of one slot on one day.</summary>
public record InsightsRun(DateOnly Date, string Slot, string Status);

public record InsightsEmails(int Sent, int Failed, int Bounced, int Complained, int? AverageSendDelaySeconds);

public record InsightsCount(string Name, int Count);

/// <param name="RevenuePaise">Captured payments in the period, in paise.</param>
/// <param name="Payments">How many payments were captured.</param>
/// <param name="ToReview">Payments in the period that were not applied to a plan, which an admin should look at.</param>
/// <param name="PaidUsers">Users whose paid period has not ended, now. A cancelled plan counts until its end.</param>
public record InsightsRevenue(long RevenuePaise, int Payments, int ToReview, int PaidUsers);

/// <param name="Days">Oldest first, every day of the period, also the empty ones.</param>
/// <param name="TopRoles">Roles by the jobs first seen in the period that match them.</param>
/// <param name="TopCompanies">Companies by their open jobs now.</param>
/// <param name="SignedUp">Users created in the period.</param>
/// <param name="Onboarded">Of those, the ones who finished onboarding.</param>
public record InsightsDto(
    int Period, DateOnly From, DateOnly To, List<InsightsDay> Days, InsightsEmails Emails, List<InsightsRun> Runs,
    List<InsightsCount> TopRoles, List<InsightsCount> TopCompanies, int SignedUp, int Onboarded, InsightsRevenue Revenue);

/// <summary>
/// The admin's performance charts, from email_deliveries, jobs, job_roles, fetch_runs, users, payments and
/// subscriptions. Eight queries however much data there is, all EF Core LINQ. Days are counted in Fetch:TimeZone, the time zone of the slots, so "morning" falls on the right day.
/// </summary>
/// <remarks>
/// Rows are grouped by day in memory, because the database's time zone conversion has no LINQ form. To keep that
/// small, each query reads only the few columns it needs, and the period is at most 30 days: about 9,000 emails at
/// the daily limit, and the new jobs of 30 days.
/// </remarks>
public sealed class InsightsAdmin(AppDbContext db, IConfiguration configuration)
{
    public const int MaxDays = 30;
    private const int TopCount = 5;
    private static readonly string[] Slots = ["morning", "afternoon", "evening"];

    public async Task<InsightsDto> GetAsync(int? days, CancellationToken ct)
    {
        var period = Math.Clamp(days ?? 14, 1, MaxDays);
        var zone = TimeZone();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        var from = today.AddDays(1 - period);
        // The start of the first day in that time zone, in UTC: Npgsql takes only UTC values for timestamptz.
        var since = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);
        DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

        var emails = await db.EmailDeliveries.AsNoTracking()
            .Where(e => e.QueuedAt >= since)
            .Select(e => new { e.Status, e.SlotType, e.QueuedAt, e.SentAt })
            .ToListAsync(ct);
        var jobs = await db.Jobs.AsNoTracking()
            .Where(j => j.FirstSeenAt >= since)
            .Select(j => new { j.FirstSeenAt, Matched = db.JobRoleMatches.Any(m => m.JobId == j.Id) })
            .ToListAsync(ct);
        var runs = await db.FetchRuns.AsNoTracking()
            .Where(r => r.StartedAt >= since)
            .OrderBy(r => r.StartedAt).ThenBy(r => r.Id)
            .Select(r => new { r.StartedAt, r.SlotType, r.Status })
            .ToListAsync(ct);
        var topRoles = await (
                from m in db.JobRoleMatches
                join j in db.Jobs on m.JobId equals j.Id
                join r in db.Roles on m.RoleId equals r.Id
                where j.FirstSeenAt >= since
                group m by r.Name into g
                orderby g.Count() descending, g.Key
                select new InsightsCount(g.Key, g.Count()))
            .Take(TopCount).ToListAsync(ct);
        var topCompanies = await (
                from j in db.Jobs
                join c in db.Companies on j.CompanyId equals c.Id
                where j.IsActive
                group j by c.Name into g
                orderby g.Count() descending, g.Key
                select new InsightsCount(g.Key, g.Count()))
            .Take(TopCount).ToListAsync(ct);
        var users = await db.Users.AsNoTracking()
            .Where(u => u.CreatedAt >= since)
            .Select(u => new { u.CreatedAt, u.OnboardingCompleted })
            .ToListAsync(ct);
        var payments = await db.Payments.AsNoTracking()
            .Where(p => (p.PaidAt ?? p.CreatedAt) >= since)
            .Select(p => new { At = p.PaidAt ?? p.CreatedAt, p.AmountPaise, p.Status })
            .ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var paidUsers = await db.Subscriptions.AsNoTracking()
            .Where(s => s.Status != "expired" && s.CurrentPeriodEnd > now)
            .Select(s => s.UserId).Distinct().CountAsync(ct);

        // Everything below is in memory, on the rows read above.
        bool InPeriod(DateOnly day) => day >= from && day <= today;
        var sent = emails.Where(e => e.SentAt is not null && InPeriod(DayOf(e.SentAt.Value))).ToList();
        // One pass over each list, then one lookup per day.
        var sentByDay = sent.GroupBy(e => (Day: DayOf(e.SentAt!.Value), e.SlotType)).ToDictionary(g => g.Key, g => g.Count());
        var jobsByDay = jobs.GroupBy(j => DayOf(j.FirstSeenAt))
            .ToDictionary(g => g.Key, g => (New: g.Count(), Matched: g.Count(j => j.Matched)));
        var captured = payments.Where(p => p.Status == "captured").ToList();
        var revenueByDay = captured.GroupBy(p => DayOf(p.At)).ToDictionary(g => g.Key, g => g.Sum(p => (long)p.AmountPaise));
        var usersByDay = users.GroupBy(u => DayOf(u.CreatedAt)).ToDictionary(g => g.Key, g => g.Count());
        var dayList = Enumerable.Range(0, period).Select(i => from.AddDays(i)).Select(day =>
        {
            int SentAt(string slot) => sentByDay.GetValueOrDefault((day, slot));
            var (newJobs, matched) = jobsByDay.GetValueOrDefault(day);
            return new InsightsDay(day, SentAt("morning"), SentAt("afternoon"), SentAt("evening"), SentAt("on_demand"), newJobs, matched,
                revenueByDay.GetValueOrDefault(day), usersByDay.GetValueOrDefault(day));
        }).ToList();

        var queuedInPeriod = emails.Where(e => InPeriod(DayOf(e.QueuedAt))).ToList();
        var delays = sent.Select(e => (e.SentAt!.Value - e.QueuedAt).TotalSeconds).ToList();
        var emailTotals = new InsightsEmails(
            sent.Count,
            queuedInPeriod.Count(e => e.Status == "failed"),
            queuedInPeriod.Count(e => e.Status == "bounced"),
            queuedInPeriod.Count(e => e.Status == "complained"),
            delays.Count == 0 ? null : (int)Math.Round(delays.Average()));

        // The newest run of each slot and day, so a retried slot shows how it ended.
        var runList = runs
            .Where(r => InPeriod(DayOf(r.StartedAt)) && Slots.Contains(r.SlotType))
            .GroupBy(r => (Day: DayOf(r.StartedAt), r.SlotType))
            .Select(g => new InsightsRun(g.Key.Day, g.Key.SlotType, g.Last().Status))
            .OrderBy(r => r.Date).ThenBy(r => Array.IndexOf(Slots, r.Slot))
            .ToList();

        var newUsers = users.Where(u => InPeriod(DayOf(u.CreatedAt))).ToList();
        var revenue = new InsightsRevenue(
            captured.Sum(p => (long)p.AmountPaise), captured.Count, payments.Count(p => p.Status == "review"), paidUsers);
        return new InsightsDto(period, from, today, dayList, emailTotals, runList, topRoles, topCompanies,
            newUsers.Count, newUsers.Count(u => u.OnboardingCompleted), revenue);
    }

    private TimeZoneInfo TimeZone()
    {
        var id = configuration["Fetch:TimeZone"] ?? "Asia/Kolkata";
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
    }
}
