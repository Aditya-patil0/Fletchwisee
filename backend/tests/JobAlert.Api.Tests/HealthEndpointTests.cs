using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JobAlert.Api.Tests;

public class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory) => _factory = factory;

    /// <summary>/health only says the process runs, so it answers even without a database. /api/health also checks
    /// the database; see AdminHealthEndpointTests.</summary>
    [Fact]
    public async Task Health_ReturnsOk_without_a_database()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("fletchwisee.example", HttpStatusCode.OK)]
    [InlineData("evil.example", HttpStatusCode.BadRequest)]
    public async Task With_AllowedHosts_set_only_the_sites_own_domain_is_answered(string host, HttpStatusCode expected)
    {
        await using var app = _factory.WithWebHostBuilder(b => b.UseSetting("AllowedHosts", "fletchwisee.example"));
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Host = host;

        Assert.Equal(expected, (await app.CreateClient().SendAsync(request)).StatusCode);
    }
}
