using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Auth;

public record AppleIdentity(string Subject, string Email, string? Name);

public interface IAppleTokenVerifier
{
    Task<AppleIdentity?> VerifyAsync(string idToken);
}

public class AppleTokenVerifier(IOptions<AppleOptions> options) : IAppleTokenVerifier
{
    private static readonly HttpClient Http = new();

    public async Task<AppleIdentity?> VerifyAsync(string idToken)
    {
        if (!options.Value.IsConfigured)
            throw new GoogleUnavailableException("Apple:ClientId is not set.");

        try
        {
            var keysJson = await Http.GetStringAsync("https://appleid.apple.com/auth/keys");
            var keys = new JsonWebKeySet(keysJson);
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken,
                new TokenValidationParameters
                {
                    ValidIssuer = "https://appleid.apple.com",
                    ValidAudience = options.Value.ClientId,
                    IssuerSigningKeys = keys.Keys,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                });

            if (!result.IsValid)
                return null;

            var subject = result.ClaimsIdentity.FindFirst("sub")?.Value;
            var email = result.ClaimsIdentity.FindFirst("email")?.Value;
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
                return null;

            var emailVerified = result.ClaimsIdentity.FindFirst("email_verified")?.Value;
            if (!bool.TryParse(emailVerified, out var verified) || !verified)
                return null;

            return new AppleIdentity(subject, email.ToLowerInvariant(), null);
        }
        catch (HttpRequestException ex)
        {
            throw new GoogleUnavailableException("Could not download Apple's signing keys.", ex);
        }
        catch (Exception ex) when (ex is ArgumentException or SecurityTokenException)
        {
            return null;
        }
    }
}
