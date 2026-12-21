using JobAlert.Core.Billing;
using JobAlert.Core.Email;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Billing;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Jobs.Boards;
using JobAlert.Infrastructure.Jobs.Search;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JobAlert.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");

        services.AddDbContext<AppDbContext>(options =>
            options
                .UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention());

        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<UnsubscribeLinks>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<Monitoring.ApiErrorLog>();

        services.AddOptions<RazorpayOptions>().Bind(configuration.GetSection(RazorpayOptions.SectionName));
        services.AddHttpClient<IPaymentProvider, RazorpayClient>();
        services.AddScoped<PlanChanger>();
        services.AddScoped<SubscriptionExpiry>();

        // Greenhouse reads its timeout, retries and backoff from the "Fetch" section, so they are set in one place.
        services.AddOptions<GreenhouseOptions>()
            .Bind(configuration.GetSection(GreenhouseOptions.SectionName))
            .Configure(o =>
            {
                var fetch = configuration.GetSection("Fetch");
                o.TimeoutSec = fetch.GetValue("TimeoutSec", o.TimeoutSec);
                o.Retries = fetch.GetValue("Retries", o.Retries);
                o.BackoffBaseMs = fetch.GetValue("BackoffBaseMs", o.BackoffBaseMs);
            });
        services.AddHttpClient<GreenhouseJobSource>(c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient<BoardHttp>(c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All,
            })
            .RemoveAllLoggers();
        services.AddSingleton<IBoardJobs, BoardJobs>();
        services.AddTransient<IJobBoard>(sp => sp.GetRequiredService<GreenhouseJobSource>());
        services.AddTransient<IJobBoard, LeverBoard>();
        services.AddTransient<IJobBoard, AshbyBoard>();
        services.AddTransient<IJobBoard, SmartRecruitersBoard>();
        services.AddTransient<IJobBoard, WorkdayBoard>();
        services.AddTransient<IJobSource, JobBoards>();

        // The job search APIs. No request logging: it would write the addresses, and two of them contain the key. No
        // redirects either, so a key is never sent to another host.
        services.AddOptions<JobApiOptions>().Bind(configuration.GetSection(JobApiOptions.SectionName));
        services.AddHttpClient<JobSearchHttp>(c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddTransient<IJobSearchApi, AdzunaApi>();
        services.AddTransient<IJobSearchApi, GoogleJobsApi>();
        services.AddTransient<IJobSearchApi, JSearchApi>();
        services.AddTransient<IJobSearchApi, BrightDataApi>();
        services.AddSingleton<ApiKeyProtector>();

        return services;
    }
}
