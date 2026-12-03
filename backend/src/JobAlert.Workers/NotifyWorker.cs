using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers;

public class NotifyWorker : BackgroundService
{
    private readonly ILogger<NotifyWorker> _logger;

    public NotifyWorker(ILogger<NotifyWorker> logger) => _logger = logger;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("NotifyWorker started");
        return Task.CompletedTask;
    }
}
