using System.Text;

namespace JobAlert.Workers.Send;

/// <summary>Good is green, Warning amber, Bad red. Neutral has no colour of its own.</summary>
public enum NoticeTone { Neutral, Good, Warning, Bad }

/// <summary>One line of a list: the label on the left, the value on the right, the note in small text below the label.</summary>
public sealed record NoticeRow(string Label, string Value = "", string Note = "", NoticeTone Tone = NoticeTone.Neutral);

/// <summary>
/// Builds the HTML of every email that is not a job alert: the admin alerts, the daily report and the payment receipt.
/// The page around it is <c>Templates/notice.html</c>, in the style of the job alerts; the blocks are added one by one,
/// from top to bottom. Every text is HTML-encoded here, so callers pass plain text.
/// </summary>
/// <remarks>Tables and inline styles on purpose: mail apps ignore most other CSS.</remarks>
public sealed class NoticeEmail(string subject, string preheader, string badge)
{
    private const string Table = "role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"";
    private const string Line = "border-top:1px solid #432757;";
    private static readonly string Page = EmailTemplateRenderer.Load("notice");

    private readonly StringBuilder _blocks = new();
    private string _footer = string.Empty;

    /// <summary>The box at the top that says what this email is about, in the colour of its tone.</summary>
    public NoticeEmail Headline(NoticeTone tone, string kicker, string title, params string[] lines)
    {
        var (background, border) = tone switch
        {
            NoticeTone.Good => ("#15302a", "#2b5f4c"),
            NoticeTone.Bad => ("#3a1528", "#7a2c48"),
            NoticeTone.Warning => ("#33240f", "#6b4c17"),
            _ => ("#3a1f4d", "#6b3f8f"),
        };
        return Block("0 0 16px 0", Card(
            $"""<div style="font-size:13px;line-height:18px;font-weight:600;color:{Colour(tone)};">{Enc(kicker)}</div>"""
            + $"""<div style="padding-top:4px;font-size:26px;line-height:32px;font-weight:800;color:#ffffff;">{Enc(title)}</div>"""
            + string.Concat(lines.Select(l => $"""<div style="padding-top:8px;font-size:15px;line-height:23px;color:#e6d8f2;">{Enc(l)}</div>""")),
            "22px 22px", background, border));
    }

    /// <summary>A row of large numbers. Four fit on a phone if the labels are short.</summary>
    public NoticeEmail Stats(params (string Number, string Label)[] stats)
    {
        var cells = stats.Select((s, i) =>
            $"""<td width="{100 / stats.Length}%" valign="top" style="padding:0 {(i == stats.Length - 1 ? 0 : 4)}px 0 {(i == 0 ? 0 : 4)}px;">"""
            + """<div style="background-color:#2a1536;border:1px solid #432757;border-radius:10px;padding:12px 8px;text-align:center;">"""
            + $"""<div style="font-size:22px;line-height:28px;font-weight:800;color:#ffffff;">{Enc(s.Number)}</div>"""
            + $"""<div style="font-size:12px;line-height:16px;color:#b9a1cf;">{Enc(s.Label)}</div></div></td>""");
        return Block("0 0 8px 0", $"<table {Table}><tr>{string.Concat(cells)}</tr></table>");
    }

    /// <summary>A picture across the email, for example the moving confetti of a receipt. Nothing without an address.</summary>
    public NoticeEmail Picture(string? url, string alt, int width, int height) => url is null ? this : Block("0 0 12px 0",
        $"""<img src="{Enc(EmailTemplateRenderer.SafeUrl(url))}" alt="{Enc(alt)}" width="{width}" height="{height}" style="display:block;width:100%;max-width:{width}px;height:auto;border:0;border-radius:12px;" />""");

    /// <summary>A green tick in a circle, a large title and lines of text: the top of good news.</summary>
    public NoticeEmail Celebrate(string title, params string[] lines) => Block("0 0 16px 0", Card(
        $"""<table {Table}><tr><td width="52" valign="top"><div style="width:40px;height:40px;border-radius:20px;background-color:#15302a;border:1px solid #2b5f4c;text-align:center;font-size:22px;line-height:40px;font-weight:800;color:#4ade80;">&#10003;</div></td>"""
        + $"""<td valign="top"><div style="font-size:24px;line-height:30px;font-weight:800;color:#ffffff;">{Enc(title)}</div>"""
        + string.Concat(lines.Select(l => $"""<div style="padding-top:6px;font-size:15px;line-height:23px;color:#e6d8f2;">{Enc(l)}</div>"""))
        + "</td></tr></table>",
        "22px 22px", "#2a1536", "#432757"));

    public NoticeEmail Heading(string text) => Block("14px 4px 10px 4px",
        $"""<div style="font-size:16px;line-height:22px;font-weight:700;color:#ffffff;">{Enc(text)}</div>""");

    /// <summary>A card with a title, a coloured status on the right, and lines of text.</summary>
    public NoticeEmail Status(string title, string note, NoticeTone tone, string status, params string[] lines)
    {
        var background = tone switch
        {
            NoticeTone.Good => "#143326",
            NoticeTone.Bad => "#471a2e",
            NoticeTone.Warning => "#43300f",
            _ => "#432757",
        };
        var small = note.Length == 0 ? "" : $""" <span style="font-weight:400;font-size:13px;color:#b9a1cf;">{Enc(note)}</span>""";
        return Block("0 0 10px 0", Card(
            $"""<table {Table}><tr><td style="font-size:16px;line-height:24px;font-weight:700;color:#ffffff;">{Enc(title)}{small}</td>"""
            + $"""<td align="right"><span style="display:inline-block;padding:4px 10px;border-radius:999px;background-color:{background};font-size:12px;line-height:16px;font-weight:700;color:{Colour(tone)};white-space:nowrap;">{Enc(status)}</span></td></tr></table>"""
            + string.Concat(lines.Select((l, i) =>
                $"""<div style="padding-top:{(i == 0 ? 8 : 2)}px;font-size:14px;line-height:21px;color:{(i == 0 ? "#e6d8f2" : "#b9a1cf")};">{Enc(l)}</div>""")),
            "16px 20px"));
    }

    /// <summary>A card with one line for each row.</summary>
    public NoticeEmail Rows(IEnumerable<NoticeRow> rows)
    {
        var cells = rows.Select((r, i) =>
        {
            var line = i == 0 ? "" : Line;
            var note = r.Note.Length == 0 ? "" : $"""<div style="font-size:13px;line-height:19px;color:#b9a1cf;">{Enc(r.Note)}</div>""";
            return $"""<tr><td valign="top" style="{line}padding:10px 0;font-size:14px;line-height:20px;color:#e6d8f2;word-break:break-word;">{Enc(r.Label)}{note}</td>"""
                + $"""<td align="right" valign="top" style="{line}padding:10px 0 10px 12px;font-size:14px;line-height:20px;font-weight:700;color:{Colour(r.Tone)};word-break:break-word;">{Enc(r.Value)}</td></tr>""";
        });
        return Block("0 0 12px 0", Card($"<table {Table}>{string.Concat(cells)}</table>", "6px 20px"));
    }

    /// <summary>A card with a title and a text, for example what to do about a problem.</summary>
    public NoticeEmail Text(string title, string text) => Block("0 0 12px 0", Card(
        $"""<div style="font-size:14px;line-height:20px;font-weight:700;color:#ffffff;">{Enc(title)}</div>"""
        + $"""<div style="padding-top:6px;font-size:14px;line-height:22px;color:#e6d8f2;">{Enc(text)}</div>""", "18px 20px"));

    /// <summary>A button, or nothing without an address (<c>App:PublicUrl</c> is not set).</summary>
    public NoticeEmail Button(string text, string? url) => url is null ? this : Block("14px 0 4px 0",
        $"""<div style="text-align:center;"><a href="{Enc(EmailTemplateRenderer.SafeUrl(url))}" style="display:inline-block;padding:12px 26px;border-radius:999px;background-color:#7c3aed;font-size:14px;line-height:20px;font-weight:700;color:#ffffff;text-decoration:none;">{Enc(text)}</a></div>""");

    /// <summary>Why the reader gets this email, at the bottom, with an optional link behind it.</summary>
    public NoticeEmail Footer(string text, string? linkText = null, string? url = null)
    {
        _footer = Enc(text);
        if (linkText is not null && url is not null)
            _footer += $""" <a href="{Enc(EmailTemplateRenderer.SafeUrl(url))}" style="color:#c4b5fd;text-decoration:underline;">{Enc(linkText)}</a>""";
        return this;
    }

    public string ToHtml() => EmailTemplateRenderer.Fill(Page, new Dictionary<string, string>
    {
        ["Subject"] = Enc(subject),
        ["Preheader"] = Enc(preheader),
        ["Badge"] = Enc(badge),
        ["BlocksHtml"] = _blocks.ToString(),
        ["FooterHtml"] = _footer,
    });

    private NoticeEmail Block(string padding, string html)
    {
        _blocks.Append($"""<tr><td style="padding:{padding};">{html}</td></tr>""").Append('\n');
        return this;
    }

    private static string Card(string html, string padding, string background = "#2f1a3b", string border = "#432757") =>
        $"""<table {Table} bgcolor="{background}" style="background-color:{background};border:1px solid {border};border-radius:12px;"><tr><td style="padding:{padding};">{html}</td></tr></table>""";

    private static string Colour(NoticeTone tone) => tone switch
    {
        NoticeTone.Good => "#4ade80",
        NoticeTone.Warning => "#fbbf24",
        NoticeTone.Bad => "#fb7185",
        _ => "#ffffff",
    };

    private static string Enc(string text) => EmailTemplateRenderer.Enc(text);
}
