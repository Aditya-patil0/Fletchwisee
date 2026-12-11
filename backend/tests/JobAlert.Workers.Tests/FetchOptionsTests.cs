using Microsoft.Extensions.Configuration;
using JobAlert.Workers.Fetch;

namespace JobAlert.Workers.Tests;

public class FetchOptionsTests
{
    [Fact]
    public void Slot_times_from_configuration_are_not_added_to_the_defaults()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Fetch:SlotTimes:0"] = "07:00", ["Fetch:SlotTimes:1"] = "13:00", ["Fetch:SlotTimes:2"] = "18:00" })
            .Build();

        var o = config.GetSection("Fetch").Get<FetchOptions>()!;

        Assert.Equal(["07:00", "13:00", "18:00"], o.SlotTimes);
    }

    [Fact]
    public void Defaults_match_the_documented_values()
    {
        var o = new FetchOptions();
        Assert.Empty(o.SlotTimes);
        Assert.Equal(["06:00", "12:00", "17:00"], FetchOptions.DefaultSlotTimes);
        Assert.Equal(new TimeOnly[] { new(6, 0), new(12, 0), new(17, 0) }, SlotScheduler.ParseSlotTimes(o));
        Assert.Equal("Asia/Kolkata", o.TimeZone);
        Assert.Equal(60, o.CheckIntervalSec);
        Assert.Equal(5, o.Concurrency);
        Assert.Equal(150, o.DelayMs);
        Assert.Equal(20, o.TimeoutSec);
        Assert.Equal(3, o.Retries);
        Assert.Equal(2, o.MaxLatenessHours);
        Assert.Equal(24, o.FirstFetchHours);
        Assert.Equal(5, o.FailureFlagThreshold);
    }
}
