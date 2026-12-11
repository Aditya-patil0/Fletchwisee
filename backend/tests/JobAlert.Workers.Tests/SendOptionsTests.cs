using JobAlert.Workers.Send;

namespace JobAlert.Workers.Tests;

public class SendOptionsTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(5, 60)]
    [InlineData(9, 60)] // the last value repeats
    [InlineData(0, 1)]
    public void Backoff_follows_the_list_and_repeats_the_last_value(int attempt, int expected)
    {
        Assert.Equal(expected, new SendOptions().BackoffMinutesFor(attempt));
    }

    [Fact]
    public void Defaults_match_the_agreed_settings()
    {
        var o = new SendOptions();
        Assert.Equal(150, o.IntervalSec);
        Assert.Equal(5, o.MaxAttempts);
        Assert.Equal(300, o.DailyLimit);
    }
}
