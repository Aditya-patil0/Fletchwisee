using JobAlert.Workers.Recovery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Workers;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers startup recovery and the two workers. Hosted services start in
    /// registration order, so recovery always finishes before a worker starts.
    /// </summary>
    public static IServiceCollection AddJobAlertWorkers(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RecoveryOptions>(configuration.GetSection(RecoveryOptions.SectionName));

        services.AddHostedService<StartupRecoveryService>();
        services.AddHostedService<FetchWorker>();
        services.AddHostedService<NotifyWorker>();

        return services;
    }
}
