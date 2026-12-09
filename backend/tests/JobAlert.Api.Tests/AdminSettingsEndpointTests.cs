using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JobAlert.Api.Tests;

public class AdminSettingsEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AdminSettingsEndpointTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Returns_the_running_settings_as_nested_json()
    {
        var response = await _factory.CreateClient().GetAsync("/api/admin/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("5", json.GetProperty("Send").GetProperty("MaxAttempts").GetString());
        Assert.Equal("150", json.GetProperty("Send").GetProperty("IntervalSec").GetString());
        Assert.Equal("smtp-relay.brevo.com", json.GetProperty("Email").GetProperty("Smtp").GetProperty("Host").GetString());
        var backoff = json.GetProperty("Send").GetProperty("BackoffMinutes").EnumerateArray().Select(x => x.GetString());
        Assert.Equal(["1", "5", "15", "30", "60"], backoff);
    }
}
