using JobAlert.Infrastructure.Jobs;

namespace JobAlert.Workers.Tests;

public class RemoteRegionsTests
{
    // Locations as they are written on real job boards.
    [Theory]
    [InlineData("Remote", "")]
    [InlineData("Remote - Anywhere in the world", "")]
    [InlineData("Global (fully remote)", "")]
    [InlineData(null, "")]
    [InlineData("Remote - India", "IN")]
    [InlineData("Remote - Bengaluru, India", "IN")]
    [InlineData("Remote, Canada; Remote, India; Remote, United States", "IN,US,CA")]
    [InlineData("Remote - US", "US")]
    [InlineData("US-Remote", "US")]
    [InlineData("Remote in the US", "US")]
    [InlineData("Remote - Texas", "US")]
    [InlineData("Remote - Indiana, USA", "US")]
    [InlineData("Remote - CO; Remote - OR", "US")]
    [InlineData("Remote, North America", "US,CA,MX")]
    [InlineData("Remote - New Mexico", "US")]
    [InlineData("Remote - South Africa", "ZA")]
    [InlineData("San Francisco, Seattle, Remote", "US")]
    [InlineData("Remote - Bermuda", "ZZ")]
    [InlineData("Remote - IN", "ZZ")] // Indiana or India: not certain enough to send
    public void Reads_the_countries_from_the_location(string? location, string expected) =>
        Assert.Equal(expected, string.Join(',', RemoteRegions.For("remote", location, "Backend Engineer, MS Azure")));

    [Theory]
    [InlineData("Remote - APAC", true)]
    [InlineData("Remote, Asia", true)]
    [InlineData("Remote - EMEA", false)]
    [InlineData("Remote - Europe", false)]
    public void Knows_which_regions_include_india(string location, bool expected) =>
        Assert.Equal(expected, RemoteRegions.For("remote", location, null).Contains("IN"));

    [Fact]
    public void The_title_counts_only_when_the_location_names_no_place()
    {
        Assert.Equal(["US"], RemoteRegions.For("remote", "Remote", "Support Engineer (US Remote)"));
        Assert.Equal(["IN"], RemoteRegions.For("remote", "Remote - India", "Support Engineer, US hours"));
    }

    [Fact]
    public void A_job_that_is_not_remote_has_none() =>
        Assert.Empty(RemoteRegions.For("onsite", "Austin, Texas", "Engineer"));
}
