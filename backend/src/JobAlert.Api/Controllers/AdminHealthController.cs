using JobAlert.Api.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>Counts, fetch runs, queues and what needs attention. Admins only.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/health")]
public class AdminHealthController(HealthAdmin health) : ControllerBase
{
    /// <param name="days">How far back the email counts go: 1 to 90, 7 when left out.</param>
    [HttpGet]
    public Task<HealthDto> Get([FromQuery] int? days, CancellationToken ct) => health.GetAsync(days, ct);
}

/// <summary>The performance charts of the Insights tab. Admins only.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/insights")]
public class AdminInsightsController(InsightsAdmin insights) : ControllerBase
{
    /// <param name="days">How many days back, 1 to 30; 14 when left out.</param>
    [HttpGet]
    public Task<InsightsDto> Get([FromQuery] int? days, CancellationToken ct) => insights.GetAsync(days, ct);
}
