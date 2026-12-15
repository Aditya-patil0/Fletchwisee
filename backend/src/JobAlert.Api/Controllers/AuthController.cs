using System.ComponentModel.DataAnnotations;
using JobAlert.Api.Auth;
using JobAlert.Api.Profile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

/// <param name="Credential">The Google ID token, named as in Google's sign-in response.</param>
public record GoogleSignInRequest([Required] string Credential);

/// <summary>The Apple identity token and optional name from Apple's first authorization response.</summary>
public record AppleSignInRequest([Required] string IdentityToken, string? Name);

/// <summary>Signing in and out.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth")]
public class AuthController(
    IGoogleTokenVerifier google,
    IAppleTokenVerifier apple,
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

    /// <summary>Exchanges an Apple identity token for a local session cookie.</summary>
    [HttpPost("apple")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<ActionResult<Dashboard>> Apple(AppleSignInRequest request, CancellationToken ct)
    {
        AppleIdentity? identity;
        try
        {
            identity = await apple.VerifyAsync(request.IdentityToken);
        }
        catch (GoogleUnavailableException ex)
        {
            logger.LogError(ex, "Apple sign-in is unavailable");
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Apple sign-in is not available.");
        }

        if (identity is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Apple sign-in failed. Please try again.");

        if (request.Name is { Length: > 0 })
            identity = identity with { Name = request.Name };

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
