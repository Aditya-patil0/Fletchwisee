using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using JobAlert.Core.Email;
using JobAlert.Core.Entities;

namespace JobAlert.Workers.Send;

/// <summary>
/// Fills the embedded HTML templates (Send/Templates) with values. Plain {{Token}} replacement, no template engine.
/// Every value is HTML-encoded, and replacement is single-pass so a value containing "{{x}}" is never expanded.
/// </summary>
public sealed partial class EmailTemplateRenderer : IEmailTemplateRenderer
{
    private static readonly string[] Plans = ["free", "pro", "premium"];

    /// <summary>The terms of Adzuna: name the API as the source, with a link, wherever its jobs are shown.</summary>
    private const string AdzunaUrl = "https://www.adzuna.com";

    private readonly Dictionary<string, string> _templates;
    private readonly string _jobRow;
    private readonly string _empty;
    private readonly TimeProvider _time;

    public EmailTemplateRenderer(TimeProvider time)
    {
        _time = time;
        _jobRow = Load("job-row");
        _empty = Load("empty");
        _templates = Plans.ToDictionary(p => p, Load);
    }

    public RenderedEmail Render(EmailTemplateModel model)
    {
        var plan = model.PlanCode.ToLowerInvariant();
        if (!_templates.TryGetValue(plan, out var template))
            throw new ArgumentException($"Unknown plan code '{model.PlanCode}'.", nameof(model));

        if (model.Jobs.Count == 0) return RenderEmpty(model, plan);

        var now = _time.GetUtcNow();
        var shown = model.Jobs.Count;
        var more = Math.Max(0, model.TotalMatches - shown);
        var firstName = FirstNameOf(model.FullName);

        var rows = string.Concat(model.Jobs.Select(j => Fill(_jobRow, new Dictionary<string, string>
        {
            ["CompanyName"] = Enc(j.CompanyName),
            ["JobTitle"] = Enc(j.Title),
            ["Meta"] = Enc(MetaOf(j, now)),
            ["JobUrl"] = Enc(SafeUrl(j.Url)),
        })));

        if (plan == "free" && more == 0)
            template = UpgradeBlock().Replace(template, string.Empty);
        if (more == 0)
            template = MoreBlock().Replace(template, string.Empty);

        if (!HasAdzuna(model))
            template = AdzunaBlock().Replace(template, string.Empty);

        var values = new Dictionary<string, string>
        {
            ["Subject"] = Enc(SubjectOf(shown, LabelOf(model.SlotType))),
            ["Preheader"] = Enc(plan == "free" && more > 0
                ? $"Top {shown} of {model.TotalMatches} matches for you"
                : $"{shown} new {(shown == 1 ? "job matches" : "jobs match")} your roles"),
            ["FirstName"] = Enc(firstName),
            ["SlotLabel"] = Enc(LabelOf(model.SlotType)),
            ["JobCount"] = shown.ToString(),
            ["TotalMatches"] = model.TotalMatches.ToString(),
            ["MoreCount"] = more.ToString(),
            ["CompanyCount"] = model.Jobs.Select(j => j.CompanyName).Distinct(StringComparer.OrdinalIgnoreCase).Count().ToString(),
            ["JobsHtml"] = rows,
            ["UnsubscribeUrl"] = Enc(SafeUrl(model.UnsubscribeUrl)),
            ["PlansUrl"] = Enc(SafeUrl(model.PlansUrl ?? string.Empty)),
            ["JobsUrl"] = Enc(SafeUrl(model.JobsUrl ?? string.Empty)),
            ["AdzunaUrl"] = AdzunaUrl,
        };

        var html = Fill(template, values);
        var subject = SubjectOf(shown, LabelOf(model.SlotType));
        return new RenderedEmail(subject, html, TextBody(model, firstName, now, more));
    }

    /// <summary>
    /// The email for an alert that found no new job, so the user knows it ran. Same for every plan; only a free user
    /// gets the note about upgrading, with a link to the plan page.
    /// </summary>
    private RenderedEmail RenderEmpty(EmailTemplateModel model, string plan)
    {
        var firstName = FirstNameOf(model.FullName);
        var slot = LabelOf(model.SlotType);
        var subject = $"No new jobs for your {slot} alert";
        var template = plan == "free" ? _empty : UpgradeBlock().Replace(_empty, string.Empty);
        var html = Fill(template, new Dictionary<string, string>
        {
            ["Subject"] = Enc(subject),
            ["Preheader"] = Enc("No new job matched your preferences this time"),
            ["FirstName"] = Enc(firstName),
            ["SlotLabel"] = Enc(slot),
            ["PlanLabel"] = Enc(plan.ToUpperInvariant()),
            ["UnsubscribeUrl"] = Enc(SafeUrl(model.UnsubscribeUrl)),
            ["PlansUrl"] = Enc(SafeUrl(model.PlansUrl ?? string.Empty)),
        });

        var text = new StringBuilder();
        text.AppendLine($"Hi {firstName}, no new jobs this time.").AppendLine();
        text.AppendLine($"Your {slot} alert ran, and no new job matched your roles, company types, work modes and cities since your last email. Your next alert will have any new match.").AppendLine();
        if (plan == "free") text.AppendLine($"Free sends one alert a day with up to 3 jobs. See plans: {SafeUrl(model.PlansUrl ?? string.Empty)}").AppendLine();
        text.AppendLine($"Unsubscribe: {SafeUrl(model.UnsubscribeUrl)}");
        text.AppendLine("This is an automated email from Fletchwisee. Please do not reply to this message.");
        return new RenderedEmail(subject, html, text.ToString());
    }

    private static bool HasAdzuna(EmailTemplateModel model) => model.Jobs.Any(j => j.Source == JobApi.Adzuna);

    /// <summary>How a slot reads in an email: "morning", or "on-demand" for an email the user asked for.</summary>
    private static string LabelOf(string slot) => slot == "on_demand" ? "on-demand" : slot;

    private static string SubjectOf(int shown, string slot) =>
        $"{shown} new {(shown == 1 ? "job" : "jobs")} for your {slot} alert";

    private static string FirstNameOf(string? fullName)
    {
        var first = fullName?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(first) ? "there" : first;
    }

    private static string MetaOf(EmailJobItem j, DateTimeOffset now)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(j.Location)) parts.Add(j.Location.Trim());
        var mode = j.WorkMode switch { "remote" => "Remote", "hybrid" => "Hybrid", "onsite" => "On-site", _ => null };
        if (mode is not null) parts.Add(mode);
        if (j.PostedAt is { } posted) parts.Add(Ago(now - posted));
        return string.Join(" · ", parts);
    }

    private static string Ago(TimeSpan age)
    {
        if (age < TimeSpan.FromHours(1)) return "just now";
        if (age < TimeSpan.FromHours(24)) return $"{(int)age.TotalHours}h ago";
        var days = (int)age.TotalDays;
        return days == 1 ? "yesterday" : $"{days} days ago";
    }

    /// <summary>Only http(s) links are allowed in href attributes. Anything else becomes "#".</summary>
    internal static string SafeUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.AbsoluteUri
            : "#";

    private static string TextBody(EmailTemplateModel m, string firstName, DateTimeOffset now, int more)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Hi {firstName}, your {LabelOf(m.SlotType)} jobs are here.").AppendLine();
        foreach (var j in m.Jobs)
        {
            sb.AppendLine($"{j.Title} at {j.CompanyName}");
            var meta = MetaOf(j, now);
            if (meta.Length > 0) sb.AppendLine(meta);
            sb.AppendLine(SafeUrl(j.Url)).AppendLine();
        }
        if (more > 0)
            sb.AppendLine(m.PlanCode.Equals("free", StringComparison.OrdinalIgnoreCase)
                ? $"+{more} more matching jobs. Upgrade to see them all: {SafeUrl(m.PlansUrl ?? string.Empty)}"
                : $"+{more} more matching jobs. See them all in your dashboard: {SafeUrl(m.JobsUrl ?? string.Empty)}").AppendLine();
        if (HasAdzuna(m)) sb.AppendLine($"Some of these jobs come from The Adzuna API: {AdzunaUrl}").AppendLine();
        sb.AppendLine($"Unsubscribe: {SafeUrl(m.UnsubscribeUrl)}");
        sb.AppendLine("This is an automated email from Fletchwisee. Please do not reply to this message.");
        return sb.ToString();
    }

    internal static string Enc(string s) => WebUtility.HtmlEncode(s);

    internal static string Fill(string template, IReadOnlyDictionary<string, string> values) =>
        Token().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var v)
            ? v
            : throw new InvalidOperationException($"Template placeholder '{m.Value}' has no value."));

    internal static string Load(string name)
    {
        var asm = typeof(EmailTemplateRenderer).Assembly;
        var resource = $"JobAlert.Workers.Send.Templates.{name}.html";
        using var stream = asm.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded template '{resource}' not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Token();

    [GeneratedRegex(@"<!--UPGRADE_START-->.*?<!--UPGRADE_END-->", RegexOptions.Singleline)]
    private static partial Regex UpgradeBlock();

    [GeneratedRegex(@"<!--ADZUNA_START-->.*?<!--ADZUNA_END-->", RegexOptions.Singleline)]
    private static partial Regex AdzunaBlock();

    [GeneratedRegex(@"<!--MORE_START-->.*?<!--MORE_END-->", RegexOptions.Singleline)]
    private static partial Regex MoreBlock();
}
