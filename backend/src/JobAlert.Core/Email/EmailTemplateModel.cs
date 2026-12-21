namespace JobAlert.Core.Email;

/// <summary>One job line in an email.</summary>
/// <param name="Source">A code from job_apis. The terms of Adzuna ask to name it.</param>
public sealed record EmailJobItem(
    string CompanyName,
    string Title,
    string? Location,
    string WorkMode,
    DateTimeOffset? PostedAt,
    string Url,
    string? Source = null);

/// <summary>Everything the renderer needs. No entities, so rendering needs no database.</summary>
/// <param name="PlanCode">free, pro or premium (copied from email_deliveries.plan_code).</param>
/// <param name="SlotType">morning, afternoon, evening, or on_demand for an email the user asked for.</param>
/// <param name="TotalMatches">All matches, from email_deliveries.total_matches. Free shows "total - shown more".</param>
/// <param name="UnsubscribeUrl">The page that unsubscribes the user, linked in the footer of every email.</param>
/// <param name="PlansUrl">The plan page of the app, built from <c>App:PublicUrl</c>. The upgrade note of a free email links to it.</param>
/// <param name="JobsUrl">The jobs page of the app. A paid email that cannot hold every match links to it.</param>
/// <remarks>An empty <c>Jobs</c> list is an email that tells the user there was no new job.</remarks>
public sealed record EmailTemplateModel(
    string PlanCode,
    string? FullName,
    string SlotType,
    int TotalMatches,
    IReadOnlyList<EmailJobItem> Jobs,
    string UnsubscribeUrl,
    string? PlansUrl = null,
    string? JobsUrl = null);

public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);
