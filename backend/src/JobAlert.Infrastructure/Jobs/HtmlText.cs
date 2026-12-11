using System.Net;
using System.Text.RegularExpressions;

namespace JobAlert.Infrastructure.Jobs;

/// <summary>Turns the HTML in a Greenhouse job description into short plain text.</summary>
public static partial class HtmlText
{
    // Descriptions come from outside, so every pattern has a time limit against runaway matching.
    private const int TimeoutMs = 1000;

    [GeneratedRegex(@"<\s*(br|/p|/div|/li|/h[1-6]|/tr)\b[^>]*>", RegexOptions.IgnoreCase, TimeoutMs)]
    private static partial Regex BlockEnd();

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, TimeoutMs)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex("<[^>]*>", RegexOptions.None, TimeoutMs)]
    private static partial Regex Tag();

    [GeneratedRegex(@"[ \t\u00A0]+", RegexOptions.None, TimeoutMs)]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\n\s*(\n\s*)*", RegexOptions.None, TimeoutMs)]
    private static partial Regex Lines();

    /// <summary>
    /// Greenhouse sends the description HTML-escaped (&amp;lt;p&amp;gt;), so it is decoded first, then
    /// the tags are removed and any entities left are decoded again.
    /// </summary>
    public static string? ToPlainText(string? content, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;

        try
        {
            return Convert(content, maxChars);
        }
        catch (RegexMatchTimeoutException)
        {
            // Odd markup that the patterns could not handle in time: keep the job, without a description.
            return null;
        }
    }

    private static string? Convert(string content, int maxChars)
    {
        var html = content.Contains('<') ? content : WebUtility.HtmlDecode(content);
        html = ScriptOrStyle().Replace(html, " ");
        html = BlockEnd().Replace(html, "\n");
        var text = WebUtility.HtmlDecode(Tag().Replace(html, " "));
        text = Spaces().Replace(text, " ");
        text = Lines().Replace(text, "\n").Trim();
        if (text.Length == 0) return null;

        return text.Length <= maxChars ? text : text[..maxChars].TrimEnd();
    }
}
