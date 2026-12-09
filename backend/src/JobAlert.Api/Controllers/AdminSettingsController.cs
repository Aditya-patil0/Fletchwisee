using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>
/// Read-only view of the settings the app is running with (appsettings.json plus environment overrides).
/// WARNING: returns every value unmasked, including secrets (SMTP key, Jwt key, connection string).
/// There is no auth yet. Put it behind admin auth, and mask secrets, before any deployment.
/// Values are strings, exactly as IConfiguration holds them. Editing comes later.
/// </summary>
[ApiController]
[Route("api/admin/settings")]
public class AdminSettingsController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public AdminSettingsController(IConfiguration configuration) => _configuration = configuration;

    [HttpGet]
    public IActionResult Get() => Ok(ToJson(_configuration));

    private static JsonObject ToJson(IConfiguration section)
    {
        var obj = new JsonObject();
        foreach (var child in section.GetChildren())
        {
            var children = child.GetChildren().ToList();
            if (children.Count == 0)
            {
                obj[child.Key] = child.Value;
            }
            else if (children.All(c => int.TryParse(c.Key, out _)))
            {
                var array = new JsonArray();
                foreach (var item in children.OrderBy(c => int.Parse(c.Key)))
                    array.Add(item.GetChildren().Any() ? ToJson(item) : (JsonNode?)item.Value);
                obj[child.Key] = array;
            }
            else
            {
                obj[child.Key] = ToJson(child);
            }
        }
        return obj;
    }
}
