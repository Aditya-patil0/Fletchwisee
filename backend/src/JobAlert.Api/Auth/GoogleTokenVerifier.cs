using Google.Apis.Auth;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;

namespace JobAlert.Api.Auth;

/// <summary>What we use from a Google account. The email is verified by Google and in lower case.</summary>
public record GoogleIdentity(string Subject, string Email, string? Name, string? PictureUrl);

/// <summary>Google sign-in cannot be used right now: it is not set up, or Google cannot be reached.</summary>
public class GoogleUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Checks Google ID tokens. An interface so tests can sign in without Google.</summary>
public interface IGoogleTokenVerifier
{
    /// <summary>Returns the account, or null if the token is not valid for this app.</summary>
    /// <exception cref="GoogleUnavailableException" />
    Task<GoogleIdentity?> VerifyAsync(string idToken);
}

public class GoogleTokenVerifier(IOptions<GoogleOptions> options) : IGoogleTokenVerifier
{
    public async Task<GoogleIdentity?> VerifyAsync(string idToken)
    {
        // Without an audience the library accepts tokens made for any other app, so never go on.
        if (!options.Value.IsConfigured)
            throw new GoogleUnavailableException("Google:ClientId is not set.");

        GoogleJsonWebSignature.Payload payload;
        try
        {
            // Checks the signature, issuer, audience and expiry.
            payload = await GoogleJsonWebSignature.ValidateAsync(
                idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [options.Value.ClientId] });
        }
        catch (Exception ex) when (ex is InvalidJwtException or FormatException or JsonException or ArgumentException)
        {
            // The library lets decoding errors through for text that only looks like a token.
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new GoogleUnavailableException("Could not download Google's signing keys.", ex);
        }

        // Alerts go to this address, and it can grant the admin role, so Google must have verified it.
        if (string.IsNullOrEmpty(payload.Email) || !payload.EmailVerified) return null;
        return new GoogleIdentity(payload.Subject, payload.Email.ToLowerInvariant(), payload.Name, payload.Picture);
    }
}
