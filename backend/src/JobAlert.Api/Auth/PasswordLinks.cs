using System.Net;
using System.Security.Cryptography;
using System.Text;
using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobAlert.Api.Auth;

/// <summary>Bound from the "App" config section.</summary>
public class AppOptions
{
    public const string SectionName = "App";

    /// <summary>
    /// The address users open, for example https://fletchwise.example. Links in emails start with it. Never taken
    /// from the request, because a forged Host header could then send a user's link to another site.
    /// </summary>
    public string PublicUrl { get; set; } = string.Empty;

    public bool HasPublicUrl => Uri.TryCreate(PublicUrl, UriKind.Absolute, out var url) && url.Scheme is "http" or "https";
}

/// <param name="Stamp">The state of the account when the link was made, see <see cref="PasswordLinks.Stamp"/>.</param>
public record PasswordLink(string Email, string Stamp);

/// <summary>
/// The emailed link to choose a password, for a new account and for a forgotten password. Opening it proves
/// that the email belongs to the user. The token in it is signed, so nothing has to be stored.
/// </summary>
public class PasswordLinks(
    IOptions<JwtOptions> jwt,
    IOptions<AppOptions> app,
    IOptions<EmailOptions> email,
    IEmailSender sender,
    IHostEnvironment environment,
    ILogger<PasswordLinks> logger)
{
    /// <summary>Differs from the session's audience, so neither token works in place of the other.</summary>
    private const string Audience = "fletchwise-password-link";
    private const string StampClaim = "stamp";

    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// Changes when the account is created or its password changes, so a link works only once and older links
    /// stop working too.
    /// </summary>
    public static string Stamp(User? user) => user is null
        ? "new"
        : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{user.Id}|{user.PasswordHash}")));

    /// <summary>Emails the link. Returns false if it could not be sent.</summary>
    public async Task<bool> SendAsync(string address, User? user, CancellationToken ct)
    {
        var canEmail = email.Value.FromAddress.Length > 0 && email.Value.MessageIdDomain.Length > 0;
        if (!app.Value.HasPublicUrl || (!canEmail && !environment.IsDevelopment()))
        {
            logger.LogError("Password links need App:PublicUrl, Email:FromAddress and Email:MessageIdDomain");
            return false;
        }

        // After "#", so the token is never sent to a server and does not end up in access logs.
        var link = $"{app.Value.PublicUrl.TrimEnd('/')}/set-password#token={CreateToken(address, user)}";
        if (!canEmail)
        {
            logger.LogWarning("Email is not set up. Password link for local development: {Link}", link);
            return true;
        }

        var result = await sender.SendAsync(Compose(address, link, isNew: user is null), ct);
        if (result.Outcome != SendOutcome.Accepted)
            logger.LogError("Password link not sent: {Outcome} {Error}", result.Outcome, result.Error);
        return result.Outcome == SendOutcome.Accepted;
    }

    /// <summary>Returns what the token was made for, or null if it is forged or expired.</summary>
    public async Task<PasswordLink?> ReadAsync(string token)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = SessionCookie.Issuer,
            ValidAudience = Audience,
            IssuerSigningKey = SessionCookie.SigningKey(jwt.Value),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.Zero,
        });
        return result.IsValid
            ? new PasswordLink((string)result.Claims[JwtRegisteredClaimNames.Email], (string)result.Claims[StampClaim])
            : null;
    }

    private string CreateToken(string address, User? user)
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = SessionCookie.Issuer,
            Audience = Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Email] = address,
                [StampClaim] = Stamp(user),
            },
            SigningCredentials = new SigningCredentials(SessionCookie.SigningKey(jwt.Value), SecurityAlgorithms.HmacSha256),
        });
    }

    private OutgoingEmail Compose(string address, string link, bool isNew)
    {
        var subject = isNew ? "Finish creating your Fletchwise account" : "Choose a new Fletchwise password";
        var intro = isNew
            ? "Open this link to choose your password and finish creating your account."
            : "Open this link to choose a new password for your account.";
        const string note = "The link works once, for one hour. If you did not ask for it, ignore this email.";
        return new OutgoingEmail(
            address, null, subject,
            $"""
            <p>{intro}</p>
            <p><a href="{WebUtility.HtmlEncode(link)}">{(isNew ? "Choose your password" : "Choose a new password")}</a></p>
            <p>{note}</p>
            """,
            $"{intro}\n\n{link}\n\n{note}\n",
            $"{Guid.NewGuid():N}@{email.Value.MessageIdDomain}");
    }
}
