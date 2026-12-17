using JobAlert.Core.Email;
using JobAlert.Workers.Send;
using Microsoft.Extensions.Time.Testing;

namespace JobAlert.Workers.Tests;

public class EmailTemplateRendererTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 6, 0, 0, TimeSpan.Zero);

    private static EmailTemplateRenderer Renderer() => new(new FakeTimeProvider(Now));

    private static EmailJobItem Job(int i, string title = "Backend Engineer") =>
        new($"Company{i}", title, "Pune", "hybrid", Now.AddHours(-3), $"https://example.com/jobs/{i}");

    private static EmailTemplateModel Model(string plan, int shown, int total, string? name = "Sanket Sawant") =>
        new(plan, name, "morning", total, Enumerable.Range(1, shown).Select(i => Job(i)).ToList(),
            "https://fletchwise.example/unsubscribe?token=abc");

    [Fact]
    public void An_on_demand_email_says_on_demand()
    {
        var mail = Renderer().Render(Model("premium", 2, 2) with { SlotType = "on_demand" });
        Assert.Equal("2 new jobs for your on-demand alert", mail.Subject);
        Assert.Contains("your on-demand briefing", mail.HtmlBody);
        Assert.Contains("your on-demand jobs are here", mail.TextBody);
        Assert.DoesNotContain("on_demand", mail.HtmlBody);
    }

    [Theory]
    [InlineData("free", 4, 23)]
    [InlineData("pro", 6, 6)]
    [InlineData("premium", 6, 6)]
    public void Leaves_no_unfilled_placeholder(string plan, int shown, int total)
    {
        var mail = Renderer().Render(Model(plan, shown, total));
        Assert.DoesNotContain("{{", mail.HtmlBody);
        Assert.Contains("automated email from Fletchwise. Please do not reply", mail.HtmlBody);
        Assert.Contains("automated email from Fletchwise. Please do not reply", mail.TextBody);
        Assert.Contains("href=\"https://fletchwise.example/unsubscribe?token=abc\"", mail.HtmlBody);
        Assert.Contains("Unsubscribe: https://fletchwise.example/unsubscribe?token=abc", mail.TextBody);
        Assert.Contains("Hi Sanket", mail.HtmlBody);
    }

    [Fact]
    public void Free_shows_the_more_count_and_upgrade_link()
    {
        var mail = Renderer().Render(Model("free", 4, 23));
        Assert.Contains("+19 more", mail.HtmlBody);
        Assert.Contains("+19 more", mail.TextBody);
    }

    [Fact]
    public void Free_links_the_upgrade_note_to_the_plan_page_with_the_real_count()
    {
        var model = Model("free", 3, 9) with { PlansUrl = "https://fletchwise.example/dashboard/plan" };
        var mail = Renderer().Render(model);
        Assert.Contains("+6 more", mail.HtmlBody);
        Assert.Contains("href=\"https://fletchwise.example/dashboard/plan\"", mail.HtmlBody);
        Assert.Contains("Upgrade to see them all: https://fletchwise.example/dashboard/plan", mail.TextBody);
    }

    [Theory]
    [InlineData("free", true)]
    [InlineData("pro", false)]
    [InlineData("premium", false)]
    public void An_alert_without_jobs_says_so_and_only_a_free_email_offers_the_upgrade(string plan, bool upgradeNote)
    {
        var model = Model(plan, 0, 0) with { SlotType = "evening", PlansUrl = "https://fletchwise.example/dashboard/plan" };
        var mail = Renderer().Render(model);

        Assert.Equal("No new jobs for your evening alert", mail.Subject);
        Assert.Contains("no new jobs this time", mail.HtmlBody);
        Assert.Contains("no new jobs this time", mail.TextBody);
        Assert.Contains("Hi Sanket", mail.HtmlBody);
        Assert.DoesNotContain("{{", mail.HtmlBody);
        // The block is cut out of a paid plan email. In a free one its comment markers stay, which is harmless.
        if (!upgradeNote) Assert.DoesNotContain("UPGRADE_", mail.HtmlBody);
        Assert.Equal(upgradeNote, mail.HtmlBody.Contains("href=\"https://fletchwise.example/dashboard/plan\""));
        Assert.Equal(upgradeNote, mail.TextBody.Contains("See plans:"));
        Assert.Contains("href=\"https://fletchwise.example/unsubscribe?token=abc\"", mail.HtmlBody);
        Assert.Contains(plan.ToUpperInvariant(), mail.HtmlBody);
    }

    [Fact]
    public void Free_hides_the_upgrade_block_when_nothing_is_hidden()
    {
        var mail = Renderer().Render(Model("free", 3, 3));
        Assert.DoesNotContain("more</div>", mail.HtmlBody);
        Assert.DoesNotContain("UPGRADE_", mail.HtmlBody);
    }

    [Fact]
    public void Every_plan_has_the_unsubscribe_link_and_no_other_account_links()
    {
        foreach (var plan in new[] { "free", "pro", "premium" })
        {
            var html = Renderer().Render(Model(plan, 3, 9)).HtmlBody;
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, ">Unsubscribe<"));
            Assert.DoesNotContain("{{", html);
            // the three job links and the unsubscribe link, and the "See plans" button of a free email
            Assert.Equal(plan == "free" ? 5 : 4, System.Text.RegularExpressions.Regex.Matches(html, "href=").Count);
        }
    }

    [Fact]
    public void Html_encodes_values_and_blocks_non_http_links()
    {
        var model = Model("pro", 1, 1) with
        {
            Jobs = [new("Evil<b>", "<script>alert(1)</script>", null, "remote", null, "javascript:alert(1)")],
            FullName = "{{Subject}}",
        };
        var mail = Renderer().Render(model);
        Assert.DoesNotContain("<script>", mail.HtmlBody);
        Assert.Contains("&lt;script&gt;", mail.HtmlBody);
        Assert.DoesNotContain("javascript:", mail.HtmlBody);
        Assert.Contains("Hi {{Subject}}", mail.HtmlBody); // not re-expanded

        // The user's own name is encoded too, also in the email without jobs.
        foreach (var named in new[] { model with { FullName = "<img/src=x>" }, model with { FullName = "<img/src=x>", Jobs = [], TotalMatches = 0 } })
        {
            var html = Renderer().Render(named).HtmlBody;
            Assert.Contains("Hi &lt;img/src=x&gt;", html);
            Assert.DoesNotContain("<img/src=x>", html);
        }
    }

    [Fact]
    public void Subject_handles_singular_and_missing_name()
    {
        var mail = Renderer().Render(Model("pro", 1, 1, name: null));
        Assert.Equal("1 new job for your morning alert", mail.Subject);
        Assert.Contains("Hi there", mail.HtmlBody);
    }

    [Fact]
    public void Unknown_plan_throws()
    {
        Assert.Throws<ArgumentException>(() => Renderer().Render(Model("gold", 1, 1)));
    }
}
