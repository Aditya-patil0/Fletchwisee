using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>
/// Read-only view of the settings the app is running with (appsettings.json plus environment overrides), for admins.
/// Only the sections listed here are returned: the configuration also holds the connection string, the Jwt key and
/// every environment variable of the server. Secrets inside a listed section are masked.
/// Values are strings, exactly as IConfiguration holds them. Editing comes later.
/// </summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/settings")]
public class AdminSettingsController : ControllerBase
{
    private static readonly string[] VisibleSections = ["Google", "Email", "Workers", "Recovery", "Fetch", "Prepare", "Send"];
    private static readonly string[] MaskedKeys = ["Username", "Password", "ApiKey", "WebhookKey"];
    // Any other setting whose name ends like this is masked too, so a secret added later is not shown by mistake.
    private static readonly string[] MaskedSuffixes = ["Key", "Secret", "Password", "Token"];

    private readonly IConfiguration _configuration;

    public AdminSettingsController(IConfiguration configuration) => _configuration = configuration;

    [HttpGet]
    public IActionResult Get()
    {
        var settings = new JsonObject();
        foreach (var name in VisibleSections)
            settings[name] = ToJson(_configuration.GetSection(name));
        return Ok(settings);
    }

    private static JsonObject ToJson(IConfiguration section)
    {
        var obj = new JsonObject();
        foreach (var child in section.GetChildren())
        {
            var children = child.GetChildren().ToList();
            if (MaskedKeys.Contains(child.Key, StringComparer.OrdinalIgnoreCase)
                || MaskedSuffixes.Any(x => child.Key.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
            {
                // Shows whether it is set, never the value.
                obj[child.Key] = string.IsNullOrEmpty(child.Value) ? "" : "***";
            }
            else if (children.Count == 0)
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
