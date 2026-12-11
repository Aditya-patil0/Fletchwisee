using System.Security.Claims;
using System.Threading.RateLimiting;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobAlert.Api.Auth;

public static class AuthSetup
{
    private const string RoleClaim = "role";

    /// <summary>Rate limit per client address, for everything that takes a password or a link.</summary>
    public const string PasswordLimit = "password";

    /// <summary>Rate limit per client address for sending links, which costs an email each time.</summary>
    public const string LinkLimit = "password-link";

    /// <summary>
    /// Google and password sign-in, with our own session cookie. Every endpoint needs a session unless it is marked
    /// <c>[AllowAnonymous]</c>; admin endpoints add <c>[Authorize(Roles = "admin")]</c>.
    /// </summary>
    public static IServiceCollection AddSignIn(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GoogleOptions>(configuration.GetSection(GoogleOptions.SectionName));
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.SectionName));
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.HasUsableKey,
                "Set Jwt__Key to a secret random value of at least 32 characters, for example from: openssl rand -base64 48")
            .Validate(o => o.LifetimeDays > 0, "Jwt:LifetimeDays must be at least 1.")
            .ValidateOnStart();

        services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();
        services.AddSingleton<SessionCookie>();
        services.AddScoped<SignInService>();

        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        // PBKDF2 with HMAC-SHA512, at the number of rounds OWASP recommends.
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
        services.AddSingleton<AttemptLimiter>();
        services.AddScoped<PasswordLinks>();
        services.AddScoped<PasswordService>();
        services.AddClientRateLimits();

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

    private static void AddClientRateLimits(this IServiceCollection services)
    {
        // Behind nginx every request comes from nginx's address; the real one is the last entry of
        // X-Forwarded-For. Trusting it is safe because only nginx can reach the backend.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            o.KnownNetworks.Clear();
            o.KnownProxies.Clear();
        });

        services.AddRateLimiter(o =>
        {
            o.AddPolicy(PasswordLimit, context => PerAddress(context, 30, TimeSpan.FromMinutes(1)));
            o.AddPolicy(LinkLimit, context => PerAddress(context, 10, TimeSpan.FromHours(1)));
            o.OnRejected = async (context, _) =>
                await Results.Problem(
                        statusCode: StatusCodes.Status429TooManyRequests, title: "Too many attempts. Please try again later.")
                    .ExecuteAsync(context.HttpContext);
        });
    }

    private static RateLimitPartition<string> PerAddress(HttpContext context, int limit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window });

    /// <summary>The signed-in user's id.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Checks the user on every request, so disabling someone, removing their admin role or changing the
    /// password works at once instead of when the session expires.
    /// </summary>
    private static async Task LoadUserAsync(TokenValidatedContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = context.Principal!.GetUserId();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == id && u.IsActive)
            .Select(u => new { u.Role, u.PasswordChangedAt })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        // Tokens store their start in whole seconds, so compare seconds.
        var startedAt = new DateTimeOffset(context.SecurityToken.ValidFrom).ToUnixTimeSeconds();
        if (user is null)
            context.Fail("The user does not exist or is disabled.");
        else if (user.PasswordChangedAt is { } changedAt && startedAt < changedAt.ToUnixTimeSeconds())
            context.Fail("The password was changed after this session started.");
        else
            ((ClaimsIdentity)context.Principal!.Identity!).AddClaim(new Claim(RoleClaim, user.Role));
    }
}
