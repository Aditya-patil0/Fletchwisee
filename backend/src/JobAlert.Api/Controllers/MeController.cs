using JobAlert.Api.Auth;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Controllers;

/// <summary>The signed-in user, as the frontend sees them.</summary>
/// <param name="Plan">Plan code: free, pro or premium.</param>
/// <param name="Role">user or admin.</param>
/// <param name="Username">Null until the user chooses one, together with a password.</param>
/// <param name="HasPassword">False for someone who only signs in with Google, so the app can offer to set one.</param>
public record CurrentUser(
    Guid Id,
    string Email,
    string? FullName,
    string? AvatarUrl,
    string Plan,
    string Role,
    bool OnboardingCompleted,
    string? Username,
    bool HasPassword);

[ApiController]
[Route("api/me")]
public class MeController(AppDbContext db) : ControllerBase
{
    /// <summary>Returns the signed-in user, or 401 without a session.</summary>
    [HttpGet]
    public Task<CurrentUser> Get(CancellationToken ct) => db.GetCurrentUserAsync(User.GetUserId(), ct);
}

public static class CurrentUserQuery
{
    public static Task<CurrentUser> GetCurrentUserAsync(this AppDbContext db, Guid userId, CancellationToken ct) =>
        db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Join(db.Plans, u => u.PlanId, p => p.Id, (u, p) => new CurrentUser(
                u.Id, u.Email, u.FullName, u.AvatarUrl, p.Code, u.Role, u.OnboardingCompleted,
                u.Username, u.PasswordHash != null))
            .SingleAsync(ct);
}
