using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobAlert.Api.Auth;

/// <summary>
/// Creates and clears the session: a signed JWT holding only the user id, in a cookie scripts cannot read.
/// The role is not in it; it is read from the database on every request.
/// </summary>
public class SessionCookie(IOptions<JwtOptions> options, IHostEnvironment environment)
{
    public const string Name = "fletchwisee_session";

    /// <summary>Issuer and audience of our tokens.</summary>
    public const string Issuer = "fletchwisee";

    public static SymmetricSecurityKey SigningKey(JwtOptions options) => new(Encoding.UTF8.GetBytes(options.Key));

    public void Append(HttpResponse response, Guid userId)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddDays(options.Value.LifetimeDays);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = userId.ToString() },
            SigningCredentials = new SigningCredentials(SigningKey(options.Value), SecurityAlgorithms.HmacSha256),
        });

        var cookie = NewCookieOptions();
        cookie.Expires = expires;
        response.Cookies.Append(Name, token, cookie);
    }

    public void Delete(HttpResponse response) => response.Cookies.Delete(Name, NewCookieOptions());

    private CookieOptions NewCookieOptions() => new()
    {
        HttpOnly = true,
        // Never sent with requests started by another site, which is our protection against CSRF.
        SameSite = SameSiteMode.Strict,
        // HTTPS only, except for local development over http.
        Secure = !environment.IsDevelopment(),
        Path = "/",
    };
}
