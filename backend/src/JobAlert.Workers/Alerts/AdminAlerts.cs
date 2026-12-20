using System.Net;
using JobAlert.Core.Email;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Alerts;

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
    /// <summary>Sends the alert. Returns how many admins it reached.</summary>
    public async Task<int> SendAsync(string subject, IReadOnlyList<string> lines, CancellationToken ct)
    {
        logger.LogWarning("Admin alert: {Subject}. {Details}", subject, string.Join(" | ", lines));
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

            var page = configuration["App:PublicUrl"]?.TrimEnd('/') is { Length: > 0 } site ? $"{site}/admin" : null;
            var text = string.Join("\n", lines) + (page is null ? "" : $"\n\nDetails: {page}") + "\n";
            var html = string.Concat(lines.Select(l => $"<p>{WebUtility.HtmlEncode(l)}</p>"))
                + (page is null ? "" : $"<p><a href=\"{WebUtility.HtmlEncode(page)}\">Open the admin health page</a></p>");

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
