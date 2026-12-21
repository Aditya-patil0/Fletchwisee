using System.ComponentModel.DataAnnotations;
using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using JobAlert.Api.Billing;
using JobAlert.Api.Profile;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Controllers;

public record AlertsRequest([Required] bool? Enabled);

public record JobMarksRequest([Required] bool? Saved, [Required] bool? Applied);

/// <summary>The signed-in user's dashboard: one call to load it, and one for each change.</summary>
[ApiController]
public class DashboardController(
    AppDbContext db, DashboardReader reader, ProfileWriter writer, OnDemandAlerts onDemand, BillingService billing, SessionCookie session) : ControllerBase
{
    private const int MarkAttempts = 3;

    /// <summary>Profile, preferences, jobs, saved jobs and recent alerts. 401 without a session.</summary>
    [HttpGet("api/dashboard")]
    public Task<Dashboard> Get(CancellationToken ct) => reader.GetAsync(User.GetUserId(), ct);

    [HttpGet("api/jobs")]
    public Task<JobPage> GetJobs(bool matches, [Range(0, 1_000_000)] int skip, CancellationToken ct) =>
        reader.GetJobsAsync(User.GetUserId(), matches, skip, ct);

    /// <summary>
    /// Saves one or more parts of the answers. Returns the new dashboard, because other preferences match
    /// other jobs.
    /// </summary>
    [HttpPut("api/me/details")]
    [RequestSizeLimit(200_000)]
    public async Task<ActionResult<Dashboard>> SaveDetails(SaveDetailsRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        return await writer.SaveAsync(userId, request, ct) is { } problem
            ? Problem(statusCode: StatusCodes.Status400BadRequest, title: problem)
            : await reader.GetAsync(userId, ct);
    }

    /// <summary>
    /// Pauses or resumes all alerts. Resuming also undoes an unsubscribe from an email link: the user is signed in and
    /// asks for the emails again.
    /// </summary>
    [HttpPut("api/me/alerts")]
    public async Task<IActionResult> SetAlerts(AlertsRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var enabled = request.Enabled!.Value;
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.AlertsEnabled, enabled)
            .SetProperty(u => u.UnsubscribedAt, u => enabled ? null : u.UnsubscribedAt)
            .SetProperty(u => u.UpdatedAt, DateTimeOffset.UtcNow), ct);
        return NoContent();
    }

    /// <summary>
    /// Asks for an email with the new matching jobs now (Premium). 403 on another plan; 409 with the reason while
    /// alerts are paused, one is already on its way, or today's was sent.
    /// </summary>
    [HttpPost("api/me/alerts/now")]
    public async Task<ActionResult<ActionDone>> SendNow(CancellationToken ct)
    {
        var outcome = await onDemand.RequestAsync(User.GetUserId(), ct);
        return outcome.Title is null
            ? Ok(new ActionDone(outcome.Value!))
            : Problem(statusCode: outcome.Status, title: outcome.Title);
    }

    /// <summary>Marks a job as saved, applied, both or neither.</summary>
    [HttpPut("api/me/jobs/{jobId:long}")]
    public async Task<IActionResult> MarkJob(long jobId, JobMarksRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        bool saved = request.Saved!.Value, applied = request.Applied!.Value;
        if (!saved && !applied)
        {
            await db.UserJobs.Where(m => m.UserId == userId && m.JobId == jobId).ExecuteDeleteAsync(ct);
            return NoContent();
        }

        // The same job may be marked from two places at once. Then the second insert is refused, and it updates the row
        // of the first one instead.
        for (var attempt = 1; ; attempt++)
        {
            var updated = await db.UserJobs.Where(m => m.UserId == userId && m.JobId == jobId).ExecuteUpdateAsync(set => set
                .SetProperty(m => m.IsSaved, saved)
                .SetProperty(m => m.AppliedAt, m => applied ? m.AppliedAt ?? DateTimeOffset.UtcNow : (DateTimeOffset?)null), ct);
            if (updated > 0) return NoContent();

            if (!await db.Jobs.AnyAsync(j => j.Id == jobId, ct))
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "This job is no longer available.");
            db.UserJobs.Add(new UserJob { UserId = userId, JobId = jobId, IsSaved = saved, AppliedAt = applied ? DateTimeOffset.UtcNow : null });
            try
            {
                await db.SaveChangesAsync(ct);
                return NoContent();
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation() && attempt < MarkAttempts)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// Deletes the account with everything that belongs to it, and signs out. A paid plan is ended at Razorpay first;
    /// 502 with the reason, and nothing deleted, if that fails. 409 for the only admin.
    /// </summary>
    [HttpDelete("api/me")]
    public async Task<IActionResult> DeleteAccount(CancellationToken ct)
    {
        var userId = User.GetUserId();
        // Without an admin nobody could manage the site, and only an admin can make another one.
        if (User.IsInRole("admin") && !await db.Users.AnyAsync(u => u.Id != userId && u.Role == "admin" && u.IsActive, ct))
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: "You are the only admin. Make someone else an admin first, then delete your account.");

        // A paid plan is ended at Razorpay first; otherwise it would keep charging someone who has no account.
        if (await billing.EndSubscriptionsForDeletionAsync(userId, ct) is { } problem)
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: problem);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // The activity log keeps that something was changed, but not the name and email in its snapshots.
        var entityId = userId.ToString();
        await db.AuditLogs.Where(a => a.EntityType == "user" && a.EntityId == entityId).ExecuteUpdateAsync(set => set
            .SetProperty(a => a.BeforeJson, (string?)null)
            .SetProperty(a => a.AfterJson, (string?)null), ct);
        // A payment that was never matched to a user has no link to this one, only the payer's email.
        await db.Payments.Where(p => p.UserId == null && db.Users.Any(u => u.Id == userId && u.Email == p.Email)).ExecuteUpdateAsync(set => set
            .SetProperty(p => p.Email, (string?)null)
            .SetProperty(p => p.RawPayload, (string?)null), ct);
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(ct); // the other tables follow by cascade
        await tx.CommitAsync(ct);
        session.Delete(Response);
        return NoContent();
    }
}
