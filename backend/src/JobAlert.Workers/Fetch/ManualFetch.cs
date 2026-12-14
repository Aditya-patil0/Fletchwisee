using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers.Fetch;

/// <summary>
/// Runs one fetch slot now, in the background, when an admin asks for it. It is the same run as the timer's
/// (<see cref="FetchProcessor.RunSlotAsync"/>): the advisory lock still applies, so it never runs beside another fetch,
/// and the slot is planned when it ends. Registered only where the workers run (Workers:Enabled).
/// </summary>
public sealed class ManualFetch(IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, ILogger<ManualFetch> logger)
{
    /// <summary>The run started last, for tests. Completed when nothing was started.</summary>
    public Task Last { get; private set; } = Task.CompletedTask;

    /// <summary>Starts the run and returns at once. The run has its own scope, because the request's ends first.</summary>
    public void Start(string slot)
    {
        var stopping = lifetime.ApplicationStopping;
        Last = Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<FetchProcessor>().RunSlotAsync(slot, stopping);
                logger.LogInformation("Manual fetch of the {Slot} slot finished: {Result}", slot, result);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                // the app is stopping; recovery statement F fails the run at the next start
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Manual fetch of the {Slot} slot failed", slot);
            }
        });
    }
}
