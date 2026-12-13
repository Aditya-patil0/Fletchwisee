using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>The job roles users follow, with the title phrases jobs are matched on. Admins only; every change is audited.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/roles")]
public class AdminRolesController(RoleAdmin roles) : ControllerBase
{
    [HttpGet]
    public Task<List<RoleDto>> List(CancellationToken ct) => roles.ListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RoleDto>> Get(int id, CancellationToken ct) =>
        await roles.GetAsync(id, ct) is { } role ? role : NotFound();

    /// <summary>Adds a role and matches the recent jobs with it.</summary>
    [HttpPost]
    public async Task<ActionResult<RoleSaved>> Create(RoleRequest request, CancellationToken ct) =>
        this.ToResult(await roles.CreateAsync(User.GetUserId(), request, ct));

    /// <summary>Changes a role. If the keywords or the active switch changed, the matches of recent jobs are rebuilt.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<RoleSaved>> Update(int id, RoleRequest request, CancellationToken ct) =>
        this.ToResult(await roles.UpdateAsync(User.GetUserId(), id, request, ct));

    /// <summary>Rebuilds the matches of recent jobs without changing the role.</summary>
    [HttpPost("{id:int}/backfill")]
    public async Task<ActionResult<RoleSaved>> Backfill(int id, CancellationToken ct) =>
        this.ToResult(await roles.BackfillAsync(User.GetUserId(), id, ct));

    /// <summary>409 while users follow the role; deactivate it instead.</summary>
    [HttpDelete("{id:int}")]
    public async Task<ActionResult<DeletedRole>> Delete(int id, CancellationToken ct) =>
        this.ToResult(await roles.DeleteAsync(User.GetUserId(), id, ct));
}
