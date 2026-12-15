using System.Security.Claims;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobAlert.Api.Auth;

public static class AuthSetup
{
    private const string RoleClaim = "role";

    /// <summary>
    /// Google sign-in, the only way in, with our own session cookie. Every endpoint needs a session unless it is marked
    /// <c>[AllowAnonymous]</c>; admin endpoints add <c>[Authorize(Roles = "admin")]</c>.
    /// </summary>
    public static IServiceCollection AddSignIn(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GoogleOptions>(configuration.GetSection(GoogleOptions.SectionName));
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));
        services.Configure<AppleOptions>(configuration.GetSection(AppleOptions.SectionName));
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.HasUsableKey,
                "Set Jwt__Key to a secret random value of at least 32 characters, for example from: openssl rand -base64 48")
            .Validate(o => o.LifetimeDays > 0, "Jwt:LifetimeDays must be at least 1.")
            .ValidateOnStart();

        services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();
        services.AddSingleton<IAppleTokenVerifier, AppleTokenVerifier>();
        services.AddSingleton<SessionCookie>();
        services.AddScoped<SignInService>();

        // The real client address behind nginx, for the logs and for any rate limit added later.
        services.AddClientAddress(configuration);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = SessionCookie.Issuer,
                    ValidAudience = SessionCookie.Issuer,
                    IssuerSigningKey = SessionCookie.SigningKey(jwt.Value),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromMinutes(1),
                    RoleClaimType = RoleClaim,
                };
                bearer.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        context.Token = context.Request.Cookies[SessionCookie.Name];
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = LoadUserAsync,
                };
            });

        services.AddAuthorization(o =>
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    /// <summary>The signed-in user's id.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Checks the user on every request, so disabling someone or removing their admin role works at once
    /// instead of when the session expires.
    /// </summary>
    private static async Task LoadUserAsync(TokenValidatedContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = context.Principal!.GetUserId();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == id && u.IsActive)
            .Select(u => new { u.Role })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (user is null)
            context.Fail("The user does not exist or is disabled.");
        else
            ((ClaimsIdentity)context.Principal!.Identity!).AddClaim(new Claim(RoleClaim, user.Role));
    }
}
