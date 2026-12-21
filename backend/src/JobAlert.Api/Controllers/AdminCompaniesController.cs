using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

public record SlugRequest([System.ComponentModel.DataAnnotations.Required] string Slug, string? AtsType, string? Host, string? Site);

/// <summary>The companies the fetch worker reads jobs from. Admins only; every change goes to the audit log.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin")]
public class AdminCompaniesController(CompanyAdmin companies) : ControllerBase
{
    [HttpGet("companies")]
    public async Task<Page<CompanyDto>> List([FromQuery] CompanyFilter filter, CancellationToken ct) =>
        await companies.ListAsync(filter, ct);

    [HttpGet("companies/{id:int}")]
    public async Task<ActionResult<CompanyDto>> Get(int id, CancellationToken ct) =>
        await companies.GetAsync(id, ct) is { } company ? company : NotFound();

    [HttpGet("company-types")]
    public Task<List<CompanyTypeDto>> Types(CancellationToken ct) => companies.TypesAsync(ct);

    [HttpPost("companies")]
    public async Task<ActionResult<CompanyDto>> Create(CompanyRequest request, CancellationToken ct) =>
        this.ToResult(await companies.CreateAsync(User.GetUserId(), request, ct));

    [HttpPut("companies/{id:int}")]
    public async Task<ActionResult<CompanyDto>> Update(int id, CompanyRequest request, CancellationToken ct) =>
        this.ToResult(await companies.UpdateAsync(User.GetUserId(), id, request, ct));

    /// <summary>Clears the failure count after the cause was fixed.</summary>
    [HttpPost("companies/{id:int}/reset-failures")]
    public async Task<ActionResult<CompanyDto>> ResetFailures(int id, CancellationToken ct) =>
        this.ToResult(await companies.ResetFailuresAsync(User.GetUserId(), id, ct));

    /// <summary>Deletes the company and its jobs for good. Needs confirm=true; deactivating is the usual way.</summary>
    [HttpDelete("companies/{id:int}")]
    public async Task<ActionResult<DeletedCompany>> Delete(int id, [FromQuery] bool confirm, CancellationToken ct) =>
        this.ToResult(await companies.DeleteAsync(User.GetUserId(), id, confirm, ct));

    /// <summary>Asks the job board service whether a board exists, without saving anything.</summary>
    [HttpPost("companies/check-slug")]
    [EnableRateLimiting(RateLimits.SlugCheck)]
    public async Task<ActionResult<SlugCheck>> CheckSlug(SlugRequest request, CancellationToken ct) =>
        this.ToResult(await companies.CheckSlugAsync(request.AtsType, request.Slug, request.Host, request.Site, ct));
}
