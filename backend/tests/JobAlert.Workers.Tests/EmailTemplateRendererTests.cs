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
            "https://app.test/u/abc", "https://app.test/prefs", "https://app.test/upgrade", "https://app.test/now");

    [Theory]
    [InlineData("free", 4, 23)]
    [InlineData("pro", 6, 6)]
    [InlineData("premium", 6, 6)]
    public void Leaves_no_unfilled_placeholder(string plan, int shown, int total)
    {
        var mail = Renderer().Render(Model(plan, shown, total));
        Assert.DoesNotContain("{{", mail.HtmlBody);
        Assert.Contains("https://app.test/u/abc", mail.HtmlBody);
        Assert.Contains("Unsubscribe", mail.TextBody);
        Assert.Contains("Hi Sanket", mail.HtmlBody);
    }

    [Fact]
    public void Free_shows_the_more_count_and_upgrade_link()
    {
        var mail = Renderer().Render(Model("free", 4, 23));
        Assert.Contains("+19 more", mail.HtmlBody);
        Assert.Contains("https://app.test/upgrade", mail.HtmlBody);
        Assert.Contains("+19 more", mail.TextBody);
    }

    [Fact]
    public void Free_hides_the_upgrade_block_when_nothing_is_hidden()
    {
        var mail = Renderer().Render(Model("free", 3, 3));
        Assert.DoesNotContain("more</div>", mail.HtmlBody);
        Assert.DoesNotContain("https://app.test/upgrade", mail.HtmlBody);
        Assert.DoesNotContain("UPGRADE_", mail.HtmlBody);
    }

    [Fact]
    public void Pro_has_no_upgrade_block_and_premium_has_on_demand()
    {
        Assert.DoesNotContain("https://app.test/upgrade", Renderer().Render(Model("pro", 6, 6)).HtmlBody);
        Assert.Contains("https://app.test/now", Renderer().Render(Model("premium", 6, 6)).HtmlBody);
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
