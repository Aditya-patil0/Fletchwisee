using JobAlert.Core.Email;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Alerts;

/// <summary>A problem that needs a person.</summary>
/// <param name="Subject">What is wrong, in a few words. Also the title of the email.</param>
/// <param name="Summary">What is known about it, in a sentence or two.</param>
/// <param name="Details">For example the latest errors, under <paramref name="DetailsTitle"/>.</param>
public sealed record AdminProblem(
    string Subject, string Summary, string? WhatToDo = null, IReadOnlyList<NoticeRow>? Details = null, string DetailsTitle = "Details");

/// <summary>
/// Emails every active admin about a problem that needs a person, such as a company that keeps failing or a fetch
/// run that failed for everyone. The workers call it only when a problem starts, so a lasting one is not repeated
/// every run. The admin health page shows the same problems for as long as they last.
/// </summary>
/// <remarks>
/// Never throws: an alert that cannot be sent is logged, and the work that found the problem goes on. Alerts are not
/// counted in <c>Send:DailyLimit</c>; there are only a few a day at most.
/// </remarks>
public sealed class AdminAlerts(
    AppDbContext db, IEmailSender sender, IOptions<EmailOptions> email, IConfiguration configuration, ILogger<AdminAlerts> logger)
{
    /// <summary>The admin health page, or null without <c>App:PublicUrl</c>.</summary>
    public string? AdminPage => configuration["App:PublicUrl"]?.TrimEnd('/') is { Length: > 0 } site ? $"{site}/admin" : null;

    /// <summary>Emails a problem. Returns how many admins it reached.</summary>
    public Task<int> SendAsync(AdminProblem problem, CancellationToken ct)
    {
        var mail = new NoticeEmail(problem.Subject, problem.Summary, "ADMIN")
            .Headline(NoticeTone.Bad, "Needs your attention", problem.Subject, problem.Summary);
        var text = new List<string> { problem.Summary };
        if (problem.Details is { Count: > 0 } details)
        {
            mail.Heading(problem.DetailsTitle).Rows(details);
            text.AddRange(["", problem.DetailsTitle + ":"]);
            text.AddRange(details.Select(TextOf));
        }
        if (problem.WhatToDo is { } whatToDo)
        {
            mail.Text("What to do", whatToDo);
            text.AddRange(["", "What to do: " + whatToDo]);
        }
        mail.Button("Open admin health page", AdminPage).Footer("You get this because you are an admin of Fletchwisee.");
        if (AdminPage is { } page) text.AddRange(["", "Details: " + page]);
        return SendAsync(problem.Subject, mail.ToHtml(), string.Join("\n", text) + "\n", ct);
    }

    /// <summary>"GET /api/me: 500 NullReferenceException", or only the label.</summary>
    private static string TextOf(NoticeRow row)
    {
        var rest = $"{row.Value} {row.Note}".Trim();
        return rest.Length == 0 ? row.Label : $"{row.Label}: {rest}";
    }

    /// <summary>Emails a subject and bodies that are ready, such as the daily report. Returns how many admins it reached.</summary>
    public async Task<int> SendAsync(string subject, string html, string text, CancellationToken ct)
    {
        logger.LogWarning("Admin alert: {Subject}. {Details}", subject, string.Join(" | ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries)));
        var options = email.Value;
        if (options.FromAddress.Length == 0 || options.MessageIdDomain.Length == 0)
        {
            logger.LogWarning("Admin alert not emailed: Email:FromAddress or Email:MessageIdDomain is not set");
            return 0;
        }

        try
        {
            var admins = await db.Users.AsNoTracking()
                .Where(u => u.Role == "admin" && u.IsActive)
                .Select(u => new { u.Email, u.FullName })
                .ToListAsync(ct);
            if (admins.Count == 0)
            {
                logger.LogWarning("Admin alert not emailed: there is no active admin");
                return 0;
            }

            var reached = 0;
            foreach (var admin in admins)
            {
                var result = await sender.SendAsync(new OutgoingEmail(
                    admin.Email, admin.FullName, $"[Fletchwisee] {subject}", html, text,
                    $"{Guid.NewGuid():N}@{options.MessageIdDomain}"), ct);
                if (result.Outcome == SendOutcome.Accepted) reached++;
                else logger.LogError("Admin alert to an admin not sent: {Outcome} {Error}", result.Outcome, result.Error);
            }
            return reached;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Admin alert could not be sent");
            return 0;
        }
    }
}
