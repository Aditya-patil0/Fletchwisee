using JobAlert.Workers.Fetch;

namespace JobAlert.Workers.Tests;

public class SlotSchedulerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 1, 0, 0, TimeSpan.Zero);

    private static string? Due(string time, params SlotRunInfo[] runs) =>
        SlotScheduler.FindDueSlot(TimeOnly.Parse(time), Now, new FetchOptions(), runs);

    private static SlotRunInfo Run(string slot, string status, int startedMinutesAgo = 5, int? finishedMinutesAgo = 1) =>
        new(slot, status, Now.AddMinutes(-startedMinutesAgo), finishedMinutesAgo is { } m ? Now.AddMinutes(-m) : null);

    [Theory]
    [InlineData("05:59", null)]
    [InlineData("06:00", "morning")]
    [InlineData("07:30", "morning")]
    [InlineData("08:00", "morning")]
    [InlineData("08:01", null)]
    [InlineData("12:00", "afternoon")]
    [InlineData("17:30", "evening")]
    [InlineData("19:01", null)]
    public void A_slot_is_due_from_its_time_until_the_lateness_window_ends(string now, string? expected) =>
        Assert.Equal(expected, Due(now));

    [Fact]
    public void A_restart_at_0620_still_runs_the_morning_slot() =>
        Assert.Equal("morning", Due("06:20"));

    [Theory]
    [InlineData("success")]
    [InlineData("partial")]
    public void A_finished_run_blocks_its_slot(string status) =>
        Assert.Null(Due("06:10", Run("morning", status)));

    [Fact]
    public void A_run_in_progress_blocks_its_slot() =>
        Assert.Null(Due("06:10", Run("morning", "running", finishedMinutesAgo: null)));

    [Fact]
    public void A_run_that_has_been_running_for_over_an_hour_is_treated_as_crashed() =>
        Assert.Equal("morning", Due("06:10", Run("morning", "running", startedMinutesAgo: 61, finishedMinutesAgo: null)));

    [Fact]
    public void Another_slots_run_does_not_block() =>
        Assert.Equal("morning", Due("06:10", Run("evening", "success")));

    [Fact]
    public void A_failed_run_is_retried_only_after_the_wait()
    {
        Assert.Null(Due("06:10", Run("morning", "failed", finishedMinutesAgo: 5)));
        Assert.Equal("morning", Due("06:10", Run("morning", "failed", startedMinutesAgo: 30, finishedMinutesAgo: 16)));
    }

    [Fact]
    public void A_slot_stops_after_the_failed_run_limit() =>
        Assert.Null(Due("06:10",
            Run("morning", "failed", 90, 80), Run("morning", "failed", 60, 50), Run("morning", "failed", 30, 20)));

    [Fact]
    public void A_failed_run_without_a_finish_time_counts_from_its_start() =>
        Assert.Equal("morning", Due("06:10", Run("morning", "failed", startedMinutesAgo: 20, finishedMinutesAgo: null)));

    [Fact]
    public void The_earliest_due_slot_wins()
    {
        var options = new FetchOptions { SlotTimes = ["06:00", "06:00", "06:00"], MaxLatenessHours = 1 };
        Assert.Equal("afternoon", SlotScheduler.FindDueSlot(new TimeOnly(6, 30), Now, options, [Run("morning", "success")]));
    }

    [Fact]
    public void Wrong_slot_times_are_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => SlotScheduler.ParseSlotTimes(new FetchOptions { SlotTimes = ["06:00"] }));
        Assert.Throws<InvalidOperationException>(() => SlotScheduler.ParseSlotTimes(new FetchOptions { SlotTimes = ["6am", "12:00", "17:00"] }));
    }
}
