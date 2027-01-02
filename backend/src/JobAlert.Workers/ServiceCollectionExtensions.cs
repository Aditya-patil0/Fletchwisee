using JobAlert.Core.Email;
using JobAlert.Workers.Billing;
using JobAlert.Workers.Alerts;
using JobAlert.Workers.Fetch;
using JobAlert.Workers.Housekeeping;
using JobAlert.Workers.Prepare;
using JobAlert.Workers.Recovery;
using JobAlert.Workers.Send;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Workers;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers startup recovery (W0) and the three workers: fetch (W1), prepare (W2), send (W3).
    /// Hosted services start in registration order, so recovery always finishes before a worker starts.
    /// Workers never call each other; they only read and write tables:
    /// W1 fills jobs, job_roles and notification_schedule (Queue 1), W2 turns due schedule rows into
    /// email_deliveries (Queue 2), W3 sends them.
    /// </summary>
    public static IServiceCollection AddJobAlertWorkers(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RecoveryOptions>(configuration.GetSection(RecoveryOptions.SectionName));
        services.Configure<FetchOptions>(configuration.GetSection(FetchOptions.SectionName));
        services.Configure<PrepareOptions>(configuration.GetSection(PrepareOptions.SectionName));
        services.Configure<SendOptions>(configuration.GetSection(SendOptions.SectionName));
        services.Configure<CleanupOptions>(configuration.GetSection(CleanupOptions.SectionName));
        services.Configure<MonitorOptions>(configuration.GetSection(MonitorOptions.SectionName));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IEmailTemplateRenderer, EmailTemplateRenderer>();
        services.AddScoped<AdminAlerts>();
        services.AddScoped<JobApiFetch>();
        services.AddScoped<FetchProcessor>();
        services.AddSingleton<ManualFetch>();
        services.AddScoped<StuckWorkRepair>();
        services.AddScoped<PrepareProcessor>();
        services.AddScoped<SendProcessor>();
        services.AddScoped<PaymentReceipts>();
        services.AddScoped<PaymentFailureNotices>();
        services.AddScoped<DataCleanup>();
        services.AddScoped<HealthMonitor>();

        services.AddHostedService<StartupRecoveryService>();
        services.AddHostedService<FetchWorker>();
        services.AddHostedService<PrepareWorker>();
        services.AddHostedService<SendWorker>();
        services.AddHostedService<BillingExpiryWorker>();
        services.AddHostedService<ReceiptWorker>();
        services.AddHostedService<CleanupWorker>();
        services.AddHostedService<MonitorWorker>();

        return services;
    }
}
