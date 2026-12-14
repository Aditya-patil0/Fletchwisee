namespace JobAlert.Core.Email;

/// <summary>One job line in an email.</summary>
public sealed record EmailJobItem(
    string CompanyName,
    string Title,
    string? Location,
    string WorkMode,
    DateTimeOffset? PostedAt,
    string Url);

/// <summary>Everything the renderer needs. No entities, so rendering needs no database.</summary>
/// <param name="PlanCode">free, pro or premium (copied from email_deliveries.plan_code).</param>
/// <param name="SlotType">morning, afternoon, evening, or on_demand for an email the user asked for.</param>
/// <param name="TotalMatches">All matches, from email_deliveries.total_matches. Free shows "total - shown more".</param>
/// <param name="UnsubscribeUrl">The page that unsubscribes the user, linked in the footer of every email.</param>
public sealed record EmailTemplateModel(
    string PlanCode,
    string? FullName,
    string SlotType,
    int TotalMatches,
    IReadOnlyList<EmailJobItem> Jobs,
    string UnsubscribeUrl);

public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);
