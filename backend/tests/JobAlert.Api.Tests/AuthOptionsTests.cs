using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Tests;

public class AuthOptionsTests
{
    [Theory]
    [InlineData("<set via Jwt__Key>")]
    [InlineData("dummy-jwt-signing-key-change-me-at-least-32-chars")] // from .env.example
    [InlineData("too-short")]
    public void The_app_does_not_start_with_a_public_or_short_key(string key)
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b => b.UseEnvironment("Production")
                .UseSetting("Encryption:Key", Convert.ToBase64String(new byte[32]))
                .UseSetting("Jwt:Key", key));

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("Jwt__Key", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<set via Google__ClientId>")]
    [InlineData("dummy-google-client-id.apps.googleusercontent.com")]
    public async Task Google_tokens_are_never_accepted_without_a_client_id(string clientId)
    {
        var verifier = new GoogleTokenVerifier(Options.Create(new GoogleOptions { ClientId = clientId }));

        await Assert.ThrowsAsync<GoogleUnavailableException>(() => verifier.VerifyAsync("any"));
    }

    [Theory]
    [InlineData("not a token")]
    [InlineData("a.b.c")]
    [InlineData("aaaa.aaaa.aaaa")] // valid base64, but not JSON
    [InlineData("bnVsbA.bnVsbA.bnVsbA")] // the JSON value null
    public async Task A_malformed_google_token_is_invalid(string token)
    {
        var verifier = new GoogleTokenVerifier(
            Options.Create(new GoogleOptions { ClientId = "123.apps.googleusercontent.com" }));

        Assert.Null(await verifier.VerifyAsync(token));
    }
}
