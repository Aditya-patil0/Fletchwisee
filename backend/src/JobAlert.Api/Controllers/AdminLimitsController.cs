using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using JobAlert.Api.Profile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>How much a user may enter in the profile. Admins only; every change is audited.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/limits")]
public class AdminLimitsController(LimitsAdmin limits) : ControllerBase
{
    [HttpGet]
    public Task<LimitsAnswer> Get(CancellationToken ct) => limits.GetAsync(ct);

    /// <summary>Saves all four values. 400 with the reason when one is outside its range or the skills range is reversed.</summary>
    [HttpPut]
    public async Task<ActionResult<LimitsAnswer>> Update(ProfileLimits request, CancellationToken ct) =>
        this.ToResult(await limits.UpdateAsync(User.GetUserId(), request, ct));
}
