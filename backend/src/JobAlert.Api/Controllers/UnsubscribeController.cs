using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using JobAlert.Api.Auth;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Controllers;

/// <summary>
/// Stops the alert emails, from the link in an email. No session is needed: the signed token in the link is the proof.
/// Only POST changes anything, because mail scanners open GET links on their own. The page at /unsubscribe asks the
/// user to confirm and then posts here; mail apps post here directly through the List-Unsubscribe-Post header.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/unsubscribe")]
public class UnsubscribeController(UnsubscribeLinks links, AppDbContext db) : ControllerBase
{
    /// <summary>
    /// Sets users.unsubscribed_at. Doing it again changes nothing. The body is ignored: mail apps send
    /// "List-Unsubscribe=One-Click" as a form, urlencoded or multipart (RFC 8058), and the page sends nothing. So there is no
    /// [Consumes] here: a type it does not list would be refused. 204, or 400 for a token that is not ours.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimits.SignIn)]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Unsubscribe([FromQuery] string? token, CancellationToken ct)
    {
        if (links.Read(token) is not { } userId)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This unsubscribe link is not valid.");

        // An unknown user (the account was deleted) gets the same answer: there is nothing left to send to.
        await db.Users.Where(u => u.Id == userId && u.UnsubscribedAt == null).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.UnsubscribedAt, DateTimeOffset.UtcNow)
            .SetProperty(u => u.UpdatedAt, DateTimeOffset.UtcNow), ct);
        return NoContent();
    }

    /// <param name="Reason">One of the reasons on the page, or null.</param>
    /// <param name="Note">Anything else the user wants to say, at most 500 characters.</param>
    public record LeaveReason(string? Reason, string? Note);

    /// <summary>
    /// Keeps why the user left, after they unsubscribed. Optional, and only for a user who is unsubscribed now; saying it
    /// again replaces the earlier answer. 204, or 400 for a token that is not ours or a reason we do not know.
    /// </summary>
    [HttpPost("reason")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> Reason([FromQuery] string? token, LeaveReason body, CancellationToken ct)
    {
        if (links.Read(token) is not { } userId)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This unsubscribe link is not valid.");
        var reason = string.IsNullOrWhiteSpace(body.Reason) ? null : body.Reason.Trim();
        if (reason is not null && !LeaveReasons.All.Contains(reason))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Choose one of the reasons.");
        var note = string.IsNullOrWhiteSpace(body.Note) ? null : body.Note.Trim();
        if (note?.Length > MaxNote) return Problem(statusCode: StatusCodes.Status400BadRequest, title: $"Please keep it under {MaxNote} characters.");

        await db.Users.Where(u => u.Id == userId && u.UnsubscribedAt != null).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.UnsubscribeReason, reason)
            .SetProperty(u => u.UnsubscribeNote, note)
            .SetProperty(u => u.UpdatedAt, DateTimeOffset.UtcNow), ct);
        return NoContent();
    }

    /// <summary>Turns the alert emails back on, from the same page, for a user who changed their mind. 204.</summary>
    [HttpPost("undo")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> Undo([FromQuery] string? token, CancellationToken ct)
    {
        if (links.Read(token) is not { } userId)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This unsubscribe link is not valid.");
        await db.Users.Where(u => u.Id == userId && u.UnsubscribedAt != null).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.UnsubscribedAt, (DateTimeOffset?)null)
            .SetProperty(u => u.AlertsEnabled, true)
            .SetProperty(u => u.UnsubscribeReason, (string?)null)
            .SetProperty(u => u.UnsubscribeNote, (string?)null)
            .SetProperty(u => u.UpdatedAt, DateTimeOffset.UtcNow), ct);
        return NoContent();
    }

    private const int MaxNote = 500;
}
