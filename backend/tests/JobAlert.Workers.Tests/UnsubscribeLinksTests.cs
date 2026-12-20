using JobAlert.Infrastructure.Email;
using Microsoft.Extensions.Configuration;

namespace JobAlert.Workers.Tests;

public class UnsubscribeLinksTests
{
    private static UnsubscribeLinks Links(string key = "a-test-signing-key-of-more-than-32-characters", string url = "https://fletchwisee.example/") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = url,
            ["Jwt:Key"] = key,
        }).Build());

    [Fact]
    public void A_token_leads_back_to_its_user_and_fits_in_a_link()
    {
        var id = Guid.NewGuid();
        var token = Links().TokenFor(id);

        Assert.Equal(id, Links().Read(token));
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.Equal($"https://fletchwisee.example/unsubscribe?token={token}", Links().PageUrl(id));
        Assert.Equal($"https://fletchwisee.example/api/unsubscribe?token={token}", Links().OneClickUrl(id));
    }

    [Fact]
    public void The_plan_page_link_is_built_from_the_site_address_setting()
    {
        Assert.Equal("https://fletchwisee.example/dashboard/plan", Links().PlansUrl);
        Assert.Equal("https://app.example.com/dashboard/plan", Links(url: "https://app.example.com").PlansUrl);
    }

    [Fact]
    public void Changed_forged_or_foreign_tokens_are_refused()
    {
        var token = Links().TokenFor(Guid.NewGuid());
        var changed = (token[0] == 'A' ? 'B' : 'A') + token[1..];

        Assert.Null(Links().Read(changed));
        Assert.Null(Links(key: "another-key-of-more-than-32-characters-long").Read(token));
        Assert.Null(Links().Read("not a token"));
        Assert.Null(Links().Read(""));
        Assert.Null(Links().Read(null));
        Assert.Null(Links().Read(new string('A', 500)));
    }

    /// <summary>A token made before the app was renamed. Links in emails already sent must go on working.</summary>
    [Fact]
    public void A_link_from_before_the_rename_still_works() =>
        Assert.Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"), Links().Read("ERERESIiMzNERFVVVVVVVUFTl4VHup_NCQYND-jj_JY"));

    [Theory]
    [InlineData("https://fletchwisee.example", true)]
    [InlineData("", false)]
    [InlineData("fletchwisee.example", false)]
    public void Links_need_the_site_address(string url, bool configured) =>
        Assert.Equal(configured, Links(url: url).IsConfigured);
}
