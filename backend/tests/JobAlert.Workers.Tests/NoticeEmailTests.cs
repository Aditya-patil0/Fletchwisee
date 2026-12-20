using JobAlert.Workers.Send;

namespace JobAlert.Workers.Tests;

/// <summary>The layout of the admin emails and the receipt.</summary>
public class NoticeEmailTests
{
    [Fact]
    public void Encodes_every_text_and_allows_only_web_links()
    {
        const string evil = "<script>{{Badge}}</script>";
        var html = new NoticeEmail(evil, evil, evil)
            .Headline(NoticeTone.Bad, evil, evil, evil).Stats((evil, evil)).Heading(evil)
            .Status(evil, evil, NoticeTone.Good, evil, evil).Rows([new(evil, evil, evil)]).Text(evil, evil)
            .Button(evil, "javascript:alert(1)").Footer(evil, evil, "javascript:alert(1)").ToHtml();

        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("javascript:", html);
        Assert.Contains("&lt;script&gt;{{Badge}}&lt;/script&gt;", html); // a text is never filled in as a template
    }

    [Fact]
    public void Without_an_address_there_is_no_button_or_link()
    {
        var html = new NoticeEmail("Subject", "Preview", "ADMIN").Button("Open", null).Footer("Why", "Contact", null).ToHtml();

        Assert.DoesNotContain("<a ", html);
        Assert.Contains("Why", html);
        Assert.DoesNotContain("{{", html);
    }
}
