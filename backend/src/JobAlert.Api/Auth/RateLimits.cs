using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace JobAlert.Api.Auth;

/// <summary>Bound from the "RateLimits" config section. All counts are per minute.</summary>
public class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    /// <summary>Every request, per signed-in user, or per client address without a session.</summary>
    public int PerMinute { get; set; } = 300;

    /// <summary>Google sign-in and unsubscribe, per client address. They need no session, so this is the brake.</summary>
    public int SignInPerMinute { get; set; } = 20;

    /// <summary>The admin's job board check, per admin, because each check calls the job board.</summary>
    public int SlugChecksPerMinute { get; set; } = 10;

    /// <summary>Starting a paid plan, per user, because each start creates a subscription at Razorpay.</summary>
    public int SubscribesPerMinute { get; set; } = 5;

    /// <summary>Asking for and checking confirmation codes, per user. Each ask sends an email.</summary>
    public int OtpPerMinute { get; set; } = 10;
}

/// <summary>
/// Limits on how often a client can call the API, in fixed one-minute windows. The counts are kept in memory, so they
/// are per instance and start again when the app restarts. 429 with a Retry-After header when a limit is reached.
/// </summary>
public static class RateLimits
{
    /// <summary>For the endpoints that work without a session: Google sign-in and unsubscribe.</summary>
    public const string SignIn = "sign-in";

    /// <summary>For endpoints that call an outside service on each request: the board check and the test of a job API.</summary>
    public const string SlugCheck = "slug-check";

    /// <summary>For starting a paid plan, which creates a Razorpay subscription each time.</summary>
    public const string Subscribe = "subscribe";

    /// <summary>For the confirmation code calls (<c>/api/otp</c>), which send an email.</summary>
    public const string Otp = "otp";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitOptions>()
            .Bind(configuration.GetSection(RateLimitOptions.SectionName))
            .Validate(o => o.PerMinute > 0 && o.SignInPerMinute > 0 && o.SlugChecksPerMinute > 0 && o.SubscribesPerMinute > 0 && o.OtpPerMinute > 0,
                "RateLimits values must be at least 1.")
            .ValidateOnStart();

        services.AddRateLimiter(o =>
        {
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsExempt(context.Request.Path)
                    ? RateLimitPartition.GetNoLimiter("exempt")
                    : Fixed(KeyOf(context), Options(context).PerMinute));
            o.AddPolicy(SignIn, context => Fixed("ip:" + context.GetClientAddress(), Options(context).SignInPerMinute));
            o.AddPolicy(SlugCheck, context => Fixed(KeyOf(context), Options(context).SlugChecksPerMinute));
            o.AddPolicy(Subscribe, context => Fixed(KeyOf(context), Options(context).SubscribesPerMinute));
            o.AddPolicy(Otp, context => Fixed(KeyOf(context), Options(context).OtpPerMinute));
            o.OnRejected = async (rejected, ct) =>
            {
                rejected.HttpContext.Response.Headers.RetryAfter = ((int)Window.TotalSeconds).ToString();
                await Results.Problem(
                        statusCode: StatusCodes.Status429TooManyRequests,
                        title: "Too many requests. Please wait a minute and try again.")
                    .ExecuteAsync(rejected.HttpContext);
            };
        });
        return services;
    }

    /// <summary>
    /// Health checks are called by monitors all the time. The Brevo webhook has its own key, and Brevo sends bursts
    /// when many emails bounce at once. Razorpay's webhook is proven by its signature.
    /// </summary>
    private static bool IsExempt(PathString path) =>
        path.StartsWithSegments("/health") || path.StartsWithSegments("/api/health")
        || path.StartsWithSegments("/api/webhooks") || path.StartsWithSegments("/api/billing/razorpay/webhook");

    /// <summary>The signed-in user, so people behind one office address do not share a limit; else the address.</summary>
    private static string KeyOf(HttpContext context) =>
        context.User.FindFirstValue(JwtRegisteredClaimNames.Sub) is { } userId
            ? "user:" + userId
            : "ip:" + context.GetClientAddress();

    private static RateLimitOptions Options(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;

    private static RateLimitPartition<string> Fixed(string key, int perMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = perMinute,
            Window = Window,
        });
}
