using System.Text.RegularExpressions;
using JobAlert.Core.Entities;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed partial record BoardLink(string AtsType, string Slug, string? Host = null, string? Site = null)
{
    public const string GreenhouseSlugRule =
        "The board slug may only use lower case letters, digits, hyphens and underscores, for example \"stripe\".";

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9_-]{0,98}\z")]
    private static partial Regex LowerSlug();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,98}\z")]
    private static partial Regex AnySlug();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9 ._&+-]{0,98}\z")]
    private static partial Regex AshbySlug();

    [GeneratedRegex(@"\A[a-z0-9-]{1,63}\.wd\d{1,4}\.myworkdayjobs\.com\z")]
    private static partial Regex WorkdayHost();

    [GeneratedRegex(@"\A[a-z]{2}(-[A-Za-z]{2,4})?\z")]
    private static partial Regex Language();

    public string Key => $"{AtsType}|{Slug}|{Site}".ToLowerInvariant();

    public static BoardLink Of(Company c) => new(c.AtsType, c.AtsSlug, c.AtsHost, c.AtsSite);

    public static bool IsWorkdayHost(string? host) => host is not null && WorkdayHost().IsMatch(host);

    public static BoardLink Tidy(string atsType, string slug, string? host, string? site)
    {
        slug = slug.Trim();
        if (atsType != JobApi.Workday) return new BoardLink(atsType, atsType == JobApi.Greenhouse ? slug.ToLowerInvariant() : slug);
        return new BoardLink(atsType, slug.ToLowerInvariant(), host?.Trim().ToLowerInvariant() ?? "", site?.Trim() ?? "");
    }

    public string? Problem() => AtsType switch
    {
        JobApi.Greenhouse => LowerSlug().IsMatch(Slug) ? null : GreenhouseSlugRule,
        JobApi.Ashby => AshbySlug().IsMatch(Slug) ? null : "Enter the board slug as it is in the address of the board, without slashes.",
        JobApi.Lever or JobApi.SmartRecruiters =>
            AnySlug().IsMatch(Slug) ? null : "The board slug may only use letters, digits, dots, hyphens and underscores.",
        JobApi.Workday =>
            !IsWorkdayHost(Host) ? "The Workday host must look like \"acme.wd5.myworkdayjobs.com\"."
            : !LowerSlug().IsMatch(Slug) ? "The Workday tenant may only use letters, digits, hyphens and underscores, for example \"acme\"."
            : !AnySlug().IsMatch(Site ?? "") ? "The Workday site may only use letters, digits, dots, hyphens and underscores, for example \"Careers\"."
            : null,
        _ => "Choose a valid board type.",
    };

    public static BoardLink? Parse(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        var host = uri.Host.ToLowerInvariant();
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        if (parts.Length == 0) return null;

        var link = host switch
        {
            "boards.greenhouse.io" or "job-boards.greenhouse.io" when parts[0] != "embed" => Tidy(JobApi.Greenhouse, parts[0], null, null),
            "jobs.lever.co" => Tidy(JobApi.Lever, parts[0], null, null),
            "jobs.ashbyhq.com" => Tidy(JobApi.Ashby, parts[0], null, null),
            "jobs.smartrecruiters.com" when parts[0] is not ("oneclick-ui" or "external-referrals") => Tidy(JobApi.SmartRecruiters, parts[0], null, null),
            _ when IsWorkdayHost(host) => Workday(host, parts),
            _ => null,
        };
        return link?.Problem() is null ? link : null;
    }

    private static BoardLink? Workday(string host, string[] parts)
    {
        var hasLanguage = Language().IsMatch(parts[0]);
        if (hasLanguage && parts.Length == 1) return null;
        var site = hasLanguage && parts[1] != "job" ? parts[1] : parts[0];
        return site == "wday" ? null : Tidy(JobApi.Workday, host.Split('.')[0], host, site);
    }
}
