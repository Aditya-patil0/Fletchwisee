using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobAlert.Api.Controllers;

/// <summary>
/// Where jobs come from: the job search APIs with their keys, the job boards, and what is searched for. Admins only; every
/// change is audited. A saved key is sent back only for a code that was emailed to the admin.
/// </summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin")]
public class AdminJobSearchController(JobSearchAdmin jobSearch, ApiKeyAccess keyAccess) : ControllerBase
{
    [HttpGet("job-search")]
    public Task<JobSearchAnswer> Get(CancellationToken ct) => jobSearch.GetAsync(ct);

    /// <summary>Saves the search words, countries, locations and numbers. 400 with the reason when one is not valid.</summary>
    [HttpPut("job-search")]
    public async Task<ActionResult<JobSearchAnswer>> Update(JobSearchValues request, CancellationToken ct) =>
        this.ToResult(await jobSearch.UpdateSettingsAsync(User.GetUserId(), request, ct));

    /// <summary>Switches an API on or off, or changes its searches per run, monthly limit or keys.</summary>
    [HttpPut("job-apis/{code}")]
    public async Task<ActionResult<JobSearchAnswer>> UpdateApi(string code, JobApiRequest request, CancellationToken ct) =>
        this.ToResult(await jobSearch.UpdateApiAsync(User.GetUserId(), code, request, ct));

    /// <summary>Makes one search with the saved keys, without storing anything.</summary>
    [HttpPost("job-apis/{code}/test")]
    [EnableRateLimiting(RateLimits.SlugCheck)]
    public async Task<ActionResult<JobApiTest>> Test(string code, CancellationToken ct) =>
        this.ToResult(await jobSearch.TestAsync(code, ct));

    [HttpPost("job-apis/keys/code")]
    [EnableRateLimiting(RateLimits.SlugCheck)]
    public async Task<ActionResult<KeyCodeSent>> SendKeyCode(CancellationToken ct) =>
        this.ToResult(await keyAccess.SendCodeAsync(User.GetUserId(), ct));

    [HttpPost("job-apis/keys")]
    [EnableRateLimiting(RateLimits.SlugCheck)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<List<ReadableKey>>> ReadKeys(KeyCodeRequest request, CancellationToken ct) =>
        this.ToResult(await keyAccess.ReadAsync(User.GetUserId(), request.Code, ct));
}
