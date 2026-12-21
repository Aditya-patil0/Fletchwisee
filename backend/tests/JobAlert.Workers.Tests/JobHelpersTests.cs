using JobAlert.Infrastructure.Jobs;

namespace JobAlert.Workers.Tests;

public class WorkModeClassifierTests
{
    [Theory]
    [InlineData("Remote - India", "Engineer", "remote")]
    [InlineData("Bengaluru", "Engineer (Remote)", "remote")]
    [InlineData("Hybrid - Pune", "Engineer", "hybrid")]
    [InlineData("Remote or hybrid, London", "Engineer", "hybrid")]
    [InlineData("San Francisco, CA", "Engineer", "unknown")]
    [InlineData("Pune (On-site)", "Engineer", "onsite")]
    [InlineData("Pune", "Engineer, in office", "onsite")]
    [InlineData(null, "Engineer", "unknown")]
    [InlineData("  ", "Engineer", "unknown")]
    public void Classifies_from_location_and_title(string? location, string title, string expected) =>
        Assert.Equal(expected, WorkModeClassifier.Classify(location, title));

    [Theory]
    [InlineData("hybrid", "hybrid,unknown")]
    [InlineData("remote,onsite", "remote,onsite,unknown")]
    [InlineData("remote", "remote")]
    [InlineData("", "")]
    public void A_job_that_does_not_say_its_work_mode_is_for_hybrid_and_onsite(string chosen, string expected) =>
        Assert.Equal(expected, string.Join(',', WorkModeClassifier.ModesFor(chosen.Split(',', StringSplitOptions.RemoveEmptyEntries))));
}

public class HtmlTextTests
{
    [Fact]
    public void Greenhouse_escaped_html_becomes_plain_text()
    {
        var text = HtmlText.ToPlainText("&lt;h2&gt;About us&lt;/h2&gt;\n&lt;p&gt;We build &amp;amp; ship.&lt;/p&gt;&lt;ul&gt;&lt;li&gt;One&lt;/li&gt;&lt;li&gt;Two&lt;/li&gt;&lt;/ul&gt;", 1000);
        Assert.Equal("About us\nWe build & ship.\nOne\nTwo", text);
    }

    [Fact]
    public void Scripts_and_styles_are_removed()
    {
        var text = HtmlText.ToPlainText("<p>Hi</p><script>alert(1)</script><style>p{}</style>", 1000);
        Assert.Equal("Hi", text);
    }

    [Fact]
    public void Long_text_is_cut_to_the_limit() =>
        Assert.Equal(10, HtmlText.ToPlainText(new string('a', 50), 10)!.Length);

    [Fact]
    public void Markup_that_would_run_away_gives_up_instead_of_hanging()
    {
        var evil = string.Concat(Enumerable.Repeat("<script ", 30_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var text = HtmlText.ToPlainText(evil, 1000); // null after the time limit, or some text; never an exception

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
        Assert.True(text is null || text.Length <= 1000);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("&lt;p&gt;&lt;/p&gt;")]
    public void Empty_content_gives_null(string? content) =>
        Assert.Null(HtmlText.ToPlainText(content, 100));
}
