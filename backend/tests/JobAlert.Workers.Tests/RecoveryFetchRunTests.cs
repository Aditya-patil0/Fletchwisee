using JobAlert.Core.Entities;
using JobAlert.Workers.Recovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

[Collection(PostgresCollection.Name)]
public class RecoveryFetchRunTests
{
    private readonly PostgresFixture _pg;

    public RecoveryFetchRunTests(PostgresFixture pg) => _pg = pg;

    private static StartupRecoveryService Service(string cs)
    {
        var services = new ServiceCollection();
        services.AddLogging().AddOptions<RecoveryOptions>();
        services.AddScoped(_ => PostgresFixture.NewContext(cs)).AddScoped<StuckWorkRepair>();
        return new StartupRecoveryService(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RecoveryOptions()),
            NullLogger<StartupRecoveryService>.Instance);
    }

    [Fact]
    public async Task Fetch_runs_stuck_for_over_an_hour_are_failed_and_recent_ones_are_left()
    {
        var cs = await _pg.CreateDatabaseAsync();
        await using (var db = PostgresFixture.NewContext(cs))
        {
            db.FetchRuns.AddRange(
                new FetchRun { SlotType = "morning", Status = "running", StartedAt = DateTimeOffset.UtcNow.AddHours(-2) },
                new FetchRun { SlotType = "afternoon", Status = "running", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-10) },
                new FetchRun { SlotType = "evening", Status = "success", StartedAt = DateTimeOffset.UtcNow.AddHours(-5), FinishedAt = DateTimeOffset.UtcNow.AddHours(-5) });
            await db.SaveChangesAsync();
        }

        await Service(cs).StartAsync(default);
        await Service(cs).StartAsync(default); // idempotent

        var runs = await PostgresFixture.NewContext(cs).FetchRuns.AsNoTracking().ToDictionaryAsync(r => r.SlotType);
        Assert.Equal("failed", runs["morning"].Status);
        Assert.Null(runs["morning"].FinishedAt);
        Assert.Equal("running", runs["afternoon"].Status);
        Assert.Equal("success", runs["evening"].Status);
    }
}
