using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>The admin's repair actions. Admins only; both are audited.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin")]
public class AdminActionsController(AdminActions actions) : ControllerBase
{
    public record FetchRequest(string? Slot);

    /// <summary>Runs a fetch slot now, in the background. 409 with the reason when it is not allowed.</summary>
    [HttpPost("fetch-runs")]
    public async Task<ActionResult<ActionDone>> RunFetch(FetchRequest request, CancellationToken ct) =>
        this.ToResult(await actions.RunFetchAsync(User.GetUserId(), request.Slot, ct));

    /// <summary>Prepares a fresh email for the slot of a failed one. 409 with the reason when it is not allowed.</summary>
    [HttpPost("emails/{id:long}/resend")]
    public async Task<ActionResult<ActionDone>> Resend(long id, CancellationToken ct) =>
        this.ToResult(await actions.ResendEmailAsync(User.GetUserId(), id, ct));
}
