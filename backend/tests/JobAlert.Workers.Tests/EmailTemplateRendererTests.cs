using JobAlert.Core.Email;
using JobAlert.Workers.Send;
using Microsoft.Extensions.Time.Testing;

namespace JobAlert.Workers.Tests;

public class EmailTemplateRendererTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 6, 0, 0, TimeSpan.Zero);

    private static readonly string[] SourceNames =
        ["Adzuna", "JSearch", "RapidAPI", "SerpApi", "Google Jobs", "Bright Data", "Greenhouse", "Ashby", "SmartRecruiters", "Workday"];

    private static EmailTemplateRenderer Renderer() => new(new FakeTimeProvider(Now));

    private static EmailJobItem Job(int i, string title = "Backend Engineer") =>
        new($"Company{i}", title, "Pune", "hybrid", Now.AddHours(-3), $"https://example.com/jobs/{i}");

    private static EmailTemplateModel Model(string plan, int shown, int total, string? name = "Sanket Sawant") =>
        new(plan, name, "morning", total, Enumerable.Range(1, shown).Select(i => Job(i)).ToList(),
            "https://fletchwisee.example/unsubscribe?token=abc");

    [Theory]
    [InlineData("free", 2, 2)]
    [InlineData("free", 3, 9)]
    [InlineData("pro", 2, 2)]
    [InlineData("pro", 3, 9)]
    [InlineData("premium", 2, 2)]
    [InlineData("premium", 3, 9)]
    [InlineData("free", 0, 0)]
    [InlineData("premium", 0, 0)]
    public void Never_names_where_the_jobs_were_found(string plan, int shown, int total)
    {
        var mail = Renderer().Render(Model(plan, shown, total));
        foreach (var name in SourceNames)
            Assert.DoesNotContain(name, mail.Subject + mail.HtmlBody + mail.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("jobs come from", mail.HtmlBody + mail.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("{{", mail.HtmlBody);
    }

    [Fact]
    public void No_template_names_where_the_jobs_were_found()
    {
        var assembly = typeof(EmailTemplateRenderer).Assembly;
        var templates = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".html", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, templates.Count);
        foreach (var template in templates)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(template)!);
            var html = reader.ReadToEnd();
            foreach (var name in SourceNames)
                Assert.DoesNotContain(name, html, StringComparison.OrdinalIgnoreCase);
        }
    }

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
        Assert.Contains("automated email from Fletchwisee. Please do not reply", mail.HtmlBody);
        Assert.Contains("automated email from Fletchwisee. Please do not reply", mail.TextBody);
        Assert.Contains("href=\"https://fletchwisee.example/unsubscribe?token=abc\"", mail.HtmlBody);
        Assert.Contains("Unsubscribe: https://fletchwisee.example/unsubscribe?token=abc", mail.TextBody);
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
        var model = Model("free", 3, 9) with { PlansUrl = "https://fletchwisee.example/dashboard/plan" };
        var mail = Renderer().Render(model);
        Assert.Contains("+6 more", mail.HtmlBody);
        Assert.Contains("href=\"https://fletchwisee.example/dashboard/plan\"", mail.HtmlBody);
        Assert.Contains("Upgrade to see them all: https://fletchwisee.example/dashboard/plan", mail.TextBody);
    }

    [Theory]
    [InlineData("free", true)]
    [InlineData("pro", false)]
    [InlineData("premium", false)]
    public void An_alert_without_jobs_says_so_and_only_a_free_email_offers_the_upgrade(string plan, bool upgradeNote)
    {
        var model = Model(plan, 0, 0) with { SlotType = "evening", PlansUrl = "https://fletchwisee.example/dashboard/plan" };
        var mail = Renderer().Render(model);

        Assert.Equal("No new jobs for your evening alert", mail.Subject);
        Assert.Contains("no new jobs this time", mail.HtmlBody);
        Assert.Contains("no new jobs this time", mail.TextBody);
        Assert.Contains("Hi Sanket", mail.HtmlBody);
        Assert.DoesNotContain("{{", mail.HtmlBody);
        // The block is cut out of a paid plan email. In a free one its comment markers stay, which is harmless.
        if (!upgradeNote) Assert.DoesNotContain("UPGRADE_", mail.HtmlBody);
        Assert.Equal(upgradeNote, mail.HtmlBody.Contains("href=\"https://fletchwisee.example/dashboard/plan\""));
        Assert.Equal(upgradeNote, mail.TextBody.Contains("See plans:"));
        Assert.Contains("href=\"https://fletchwisee.example/unsubscribe?token=abc\"", mail.HtmlBody);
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
            // the three job links, the unsubscribe link, and for the other matches "See plans" (free) or the dashboard (paid)
            Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(html, "href=").Count);
        }
    }

    [Theory]
    [InlineData("pro")]
    [InlineData("premium")]
    public void A_paid_email_that_cannot_hold_every_match_links_to_the_dashboard(string plan)
    {
        var mail = Renderer().Render(Model(plan, 3, 9) with { JobsUrl = "https://fletchwisee.example/dashboard/jobs" });
        Assert.Contains("+6 more", mail.HtmlBody);
        Assert.Contains("href=\"https://fletchwisee.example/dashboard/jobs\"", mail.HtmlBody);
        Assert.Contains("+6 more matching jobs. See them all in your dashboard: https://fletchwisee.example/dashboard/jobs", mail.TextBody);

        Assert.DoesNotContain("more", Renderer().Render(Model(plan, 3, 3)).TextBody);
        Assert.DoesNotContain("See them all", Renderer().Render(Model(plan, 3, 3)).HtmlBody);
    }

    [Fact]
    public void The_longest_email_is_short_enough_for_gmail()
    {
        // Gmail cuts an email off at 102 KB. Long texts in every job, as many jobs as an email may have.
        var jobs = Enumerable.Range(1, new Prepare.PrepareOptions().MaxJobsPerEmail).Select(i => new EmailJobItem(
            $"A company with quite a long name & {i}", new string('T', 120), new string('L', 100), "hybrid", Now.AddDays(-3),
            "https://boards.greenhouse.io/company/jobs/" + new string('9', 160))).ToList();
        foreach (var plan in new[] { "pro", "premium" })
        {
            var html = Renderer().Render(Model(plan, 1, 500) with { Jobs = jobs, JobsUrl = "https://fletchwisee.example/dashboard/jobs" }).HtmlBody;
            Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(html), 1, 90 * 1024);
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
