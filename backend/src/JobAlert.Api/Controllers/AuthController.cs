using System.ComponentModel.DataAnnotations;
using JobAlert.Api.Auth;
using JobAlert.Api.Profile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

/// <param name="Credential">The Google ID token, named as in Google's sign-in response.</param>
public record GoogleSignInRequest([Required] string Credential);

/// <summary>Signing in and out.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth")]
public class AuthController(
    IGoogleTokenVerifier google,
    SignInService signIn,
    SessionCookie session,
    DashboardReader dashboard,
    ILogger<AuthController> logger) : ControllerBase
{
    /// <summary>
    /// Exchanges a Google ID token for a session cookie. Creates the user on first sign-in. Returns the dashboard,
    /// so the app needs no second call.
    /// </summary>
    [HttpPost("google")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<ActionResult<Dashboard>> Google(GoogleSignInRequest request, CancellationToken ct)
    {
        GoogleIdentity? identity;
        try
        {
            identity = await google.VerifyAsync(request.Credential);
        }
        catch (GoogleUnavailableException ex)
        {
            logger.LogError(ex, "Google sign-in is unavailable");
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Google sign-in is not available.");
        }

        if (identity is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Google sign-in failed. Please try again.");

        var result = await signIn.SignInAsync(identity, ct);
        switch (result.Status)
        {
            case SignInStatus.Disabled:
                return Problem(statusCode: StatusCodes.Status403Forbidden, title: "This account is disabled.");
            case SignInStatus.EmailInUse:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Another account already uses this email.");
        }

        session.Append(Response, result.UserId);
        return await dashboard.GetAsync(result.UserId, ct);
    }

    /// <summary>Removes the session cookie. Also works without a session.</summary>
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        session.Delete(Response);
        return NoContent();
    }
}
