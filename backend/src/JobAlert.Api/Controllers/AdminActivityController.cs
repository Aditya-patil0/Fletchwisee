using JobAlert.Api.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>The audit log of admin changes, newest first. Admins only; read-only.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/activity")]
public class AdminActivityController(ActivityAdmin activity) : ControllerBase
{
    [HttpGet]
    public Task<Page<ActivityEntry>> List([FromQuery] ActivityFilter filter, CancellationToken ct) =>
        activity.ListAsync(filter, ct);
}
