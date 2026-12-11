using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using JobAlert.Api.Auth;
using JobAlert.Api.Profile;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

/// <param name="Login">Email or username.</param>
public record PasswordSignInRequest([Required, MaxLength(320)] string Login, [Required, MaxLength(PasswordRules.MaxLength)] string Password);

public record PasswordLinkRequest([Required, MaxLength(320)] string Email);

public record PasswordLinkInfoRequest([Required] string Token);

/// <param name="Email">The address the link was sent to.</param>
/// <param name="IsNewAccount">True if there is no account yet, so a username is needed too.</param>
/// <param name="Username">The username of the existing account, if it has one.</param>
public record PasswordLinkInfo(string Email, bool IsNewAccount, string? Username);

/// <param name="Username">Required for a new account. Ignored if the account already has one.</param>
/// <param name="FullName">Only used for a new account.</param>
public record SetPasswordRequest(
    [Required] string Token, [Required] string Password, string? Username, [MaxLength(200)] string? FullName);

/// <param name="CurrentPassword">Required if the account already has a password.</param>
public record ChangePasswordRequest(string? CurrentPassword, [Required] string NewPassword, string? Username);

/// <summary>Email and password, for users who do not use Google.</summary>
[ApiController]
[EnableRateLimiting(AuthSetup.PasswordLimit)]
public class PasswordController(
    PasswordService passwords, PasswordNotice notice, SessionCookie session, AppDbContext db,
    DashboardReader dashboard) : ControllerBase
{
    /// <summary>Signs in with an email or username. Returns the dashboard, so the app needs no second call.</summary>
    [AllowAnonymous]
    [HttpPost("api/auth/password/sign-in")]
    public async Task<ActionResult<Dashboard>> SignIn(PasswordSignInRequest request, CancellationToken ct) =>
        await OpenDashboardAsync(await passwords.SignInAsync(request.Login, request.Password, HttpContext.GetClientAddress(), ct), ct);

    /// <summary>
    /// Emails a link to choose a password, to sign up or after forgetting it. The answer is the same whether or
    /// not the address has an account.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(AuthSetup.LinkLimit)]
    [HttpPost("api/auth/password/link")]
    public async Task<IActionResult> SendLink(PasswordLinkRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        // The second check refuses forms such as "Name <a@b.com>".
        if (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            return Invalid("Enter a valid email address.");

        return await passwords.SendLinkAsync(email, ct)
            ? Accepted()
            : Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "We could not send the email. Please try again later.");
    }

    /// <summary>What the page behind the link needs to show. A POST, so the token does not end up in logs.</summary>
    [AllowAnonymous]
    [HttpPost("api/auth/password/link/info")]
    public async Task<ActionResult<PasswordLinkInfo>> GetLinkInfo(PasswordLinkInfoRequest request, CancellationToken ct) =>
        await passwords.ReadLinkAsync(request.Token, ct) is { } link
            ? new PasswordLinkInfo(link.Email, link.User is null, link.User?.Username)
            : InvalidLink();

    /// <summary>Sets the password with the token from the link, and signs in.</summary>
    [AllowAnonymous]
    [HttpPost("api/auth/password")]
    public async Task<ActionResult<Dashboard>> Set(SetPasswordRequest request, CancellationToken ct)
    {
        var username = Clean(request.Username)?.ToLowerInvariant();
        if (Check(request.Password, username) is { } problem) return problem;

        return await OpenDashboardAsync(
            await passwords.SetWithLinkAsync(request.Token, request.Password, username, Clean(request.FullName), ct), ct);
    }

    /// <summary>
    /// Sets the first password of someone who just signed in with Google, or changes a password. Signs out other devices.
    /// </summary>
    [HttpPut("api/me/password")]
    public async Task<ActionResult<CurrentUser>> Change(ChangePasswordRequest request, CancellationToken ct)
    {
        var username = Clean(request.Username)?.ToLowerInvariant();
        if (Check(request.NewPassword, username) is { } problem) return problem;

        var result = await passwords.ChangeAsync(
            User.GetUserId(), User.GetSessionStart(), request.CurrentPassword, request.NewPassword, username,
            HttpContext.GetClientAddress(), ct);
        // Not 401, which would mean that the session has ended.
        if (result.Status == PasswordStatus.WrongPassword) return Invalid("The current password is not right.");
        return StartSession(result) ?? (ActionResult<CurrentUser>)await db.GetCurrentUserAsync(result.UserId, ct);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private ObjectResult? Check(string password, string? username)
    {
        if (PasswordRules.Check(password) is { } missing) return Invalid(missing);
        return username is null || PasswordRules.IsUsername(username)
            ? null
            : Invalid("Use 3 to 30 letters, numbers, dots or underscores for the username.");
    }

    private ObjectResult Invalid(string title) => Problem(statusCode: StatusCodes.Status400BadRequest, title: title);

    private ObjectResult InvalidLink() => Invalid("This link has expired or was already used. Please ask for a new one.");

    private async Task<ActionResult<Dashboard>> OpenDashboardAsync(PasswordResult result, CancellationToken ct) =>
        StartSession(result) ?? (ActionResult<Dashboard>)await dashboard.GetAsync(result.UserId, ct);

    /// <summary>Starts a new session and returns null, or returns the problem.</summary>
    private ObjectResult? StartSession(PasswordResult result)
    {
        switch (result.Status)
        {
            case PasswordStatus.Success:
                session.Append(Response, result.UserId);
                // After the response, because sending an email can take long and must not hold the user up.
                if (result.ChangedFor is { } email) Response.OnCompleted(() => notice.SendAsync(email));
                return null;
            case PasswordStatus.InvalidLink:
                return InvalidLink();
            case PasswordStatus.NeedsUsername:
                return Invalid("Choose a username.");
            case PasswordStatus.UsernameTaken:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "This username is already taken.");
            case PasswordStatus.Disabled:
                return Problem(statusCode: StatusCodes.Status403Forbidden, title: "This account is disabled.");
            case PasswordStatus.NeedsRecentSignIn:
                return Problem(statusCode: StatusCodes.Status403Forbidden,
                    title: "Please sign in with Google again, or ask for a link by email to set a password.");
            case PasswordStatus.TooManyAttempts:
                return Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many attempts. Please try again in 15 minutes.");
            default:
                return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The email, username or password is not right.");
        }
    }
}
