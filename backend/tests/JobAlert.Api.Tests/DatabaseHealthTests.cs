using JobAlert.Api.Monitoring;

namespace JobAlert.Api.Tests;

/// <summary>The check behind /api/health: it must not reach the database for every request.</summary>
public class DatabaseHealthTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task Many_calls_at_once_check_the_database_once()
    {
        var checks = 0;
        var health = new DatabaseHealth(async _ => { Interlocked.Increment(ref checks); await Task.Delay(50); return true; }, new ManualClock());

        var answers = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => health.IsHealthyAsync(CancellationToken.None)));

        Assert.All(answers, Assert.True);
        Assert.Equal(1, checks);
    }

    [Fact]
    public async Task The_answer_is_kept_for_a_few_seconds_and_then_checked_again()
    {
        var clock = new ManualClock();
        var checks = 0;
        var up = true;
        var health = new DatabaseHealth(_ => { checks++; return Task.FromResult(up); }, clock);

        Assert.True(await health.IsHealthyAsync(CancellationToken.None));
        up = false; // the database goes down, but the last answer is still fresh
        clock.Now += DatabaseHealth.Lifetime - TimeSpan.FromSeconds(1);
        Assert.True(await health.IsHealthyAsync(CancellationToken.None));
        Assert.Equal(1, checks);

        clock.Now += TimeSpan.FromSeconds(2);
        Assert.False(await health.IsHealthyAsync(CancellationToken.None));
        Assert.Equal(2, checks);
    }

    [Fact]
    public async Task A_failing_check_counts_as_down_and_is_kept_too()
    {
        var checks = 0;
        var health = new DatabaseHealth(_ => { checks++; throw new InvalidOperationException("no connection"); }, new ManualClock());

        Assert.False(await health.IsHealthyAsync(CancellationToken.None));
        Assert.False(await health.IsHealthyAsync(CancellationToken.None));
        Assert.Equal(1, checks);
    }

    [Fact]
    public async Task A_check_that_hangs_is_cut_off_and_counts_as_down()
    {
        var health = new DatabaseHealth(async ct => { await Task.Delay(Timeout.Infinite, ct); return true; }, new ManualClock());

        var started = DateTime.UtcNow;
        Assert.False(await health.IsHealthyAsync(CancellationToken.None));
        Assert.True(DateTime.UtcNow - started < DatabaseHealth.Timeout + TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_not_an_answer()
    {
        var health = new DatabaseHealth(async ct => { await Task.Delay(Timeout.Infinite, ct); return true; }, new ManualClock());
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => health.IsHealthyAsync(cancelled.Token));
    }
}
