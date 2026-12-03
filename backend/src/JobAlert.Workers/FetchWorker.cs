using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers;

public class FetchWorker : BackgroundService
{
    private readonly ILogger<FetchWorker> _logger;

    public FetchWorker(ILogger<FetchWorker> logger) => _logger = logger;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("FetchWorker started");
        return Task.CompletedTask;
    }
}
