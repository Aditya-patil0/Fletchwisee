using JobAlert.Api.Monitoring;
using Microsoft.Extensions.Configuration;

namespace JobAlert.Api.Tests;

public class ConfigurationWarningsTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void Good_production_settings_give_no_warning()
    {
        var warnings = ConfigurationWarnings.Find(Config(
            ("Email:MessageIdDomain", "mail.fletchwisee.app"), ("Email:WebhookKey", "k"), ("App:PublicUrl", "https://fletchwisee.app"),
            ("Fetch:SlotTimes:0", "06:00"), ("Fetch:SlotTimes:1", "12:00"), ("Fetch:SlotTimes:2", "17:00")));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Local_test_settings_are_all_reported()
    {
        var warnings = ConfigurationWarnings.Find(Config(
            ("Email:MessageIdDomain", "localhost"), ("Email:WebhookKey", ""), ("App:PublicUrl", "http://localhost:5173"),
            ("Fetch:SlotTimes:0", "00:00"), ("Fetch:SlotTimes:1", "00:00"), ("Fetch:SlotTimes:2", "00:00")));
        Assert.Equal(4, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("MessageIdDomain"));
        Assert.Contains(warnings, w => w.Contains("WebhookKey"));
        Assert.Contains(warnings, w => w.Contains("PublicUrl"));
        Assert.Contains(warnings, w => w.Contains("SlotTimes"));
    }

    [Fact]
    public void Missing_values_are_reported()
    {
        var warnings = ConfigurationWarnings.Find(Config());
        Assert.Equal(3, warnings.Count);
    }
}
