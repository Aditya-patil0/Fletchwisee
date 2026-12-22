using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>Everyone who signed up. Admins only; every change goes to the audit log.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/users")]
public class AdminUsersController(UserAdmin users, UserExport export) : ControllerBase
{
    /// <summary>
    /// Every user as an Excel file, with the chosen column groups (comma separated, see <see cref="UserExport.Groups"/>).
    /// Needs the emailed code for users_export; without it the answer is 403 otp_required.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? columns, CancellationToken ct)
    {
        var outcome = await export.ExportAsync(User.GetUserId(), columns, ct);
        if (outcome.Title is not null) return this.ToResult(outcome).Result!;
        return File(outcome.Value!.Content, XlsxWriter.ContentType, outcome.Value.FileName);
    }

    [HttpGet]
    public Task<Page<AdminUserRow>> List([FromQuery] UserFilter filter, CancellationToken ct) => users.ListAsync(filter, ct);

    /// <summary>Preferences, alert times and the last 10 emails. The phone number is never sent.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminUserDetails>> Get(Guid id, CancellationToken ct) =>
        await users.GetAsync(id, ct) is { } user ? user : NotFound();

    /// <summary>Changes the plan, the admin role or whether the user may sign in.</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AdminUserDetails>> Update(Guid id, UserChange change, CancellationToken ct) =>
        this.ToResult(await users.UpdateAsync(User.GetUserId(), id, change, ct));
}
