using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using JobAlert.Api.Otp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

/// <summary>
/// Confirmation codes for risky actions. One set of calls for every purpose (<c>OtpPurposes</c>): the app sends the
/// purpose, and the server that does the action checks the flag itself. Needs a session; the purpose decides who may ask.
/// </summary>
[ApiController]
[Authorize]
[Route("api/otp")]
[EnableRateLimiting(RateLimits.Otp)]
public class OtpController(OtpService otp) : ControllerBase
{
    /// <summary>Emails a code to the signed-in user and answers the id of the request. The code is never in the answer.</summary>
    [HttpPost("send")]
    public async Task<ActionResult<OtpSent>> Send(OtpSendRequest request, CancellationToken ct) =>
        this.ToResult(await otp.SendAsync(User.GetUserId(), request.Purpose, ct));

    /// <summary>True or false for the code. A right code unlocks the purpose for a while.</summary>
    [HttpPost("verify")]
    public async Task<ActionResult<OtpVerified>> Verify(OtpVerifyRequest request, CancellationToken ct) =>
        this.ToResult(await otp.VerifyAsync(User.GetUserId(), request.ChallengeId, request.Code, ct));

    /// <summary>Whether a purpose is unlocked now, so the app can skip the dialog.</summary>
    [HttpGet("status")]
    public async Task<ActionResult<OtpStatus>> Status([FromQuery] string purpose, CancellationToken ct) =>
        Core.Entities.OtpPurposes.All.Contains(purpose)
            ? await otp.StatusAsync(User.GetUserId(), purpose, ct)
            : Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown purpose.");
}
