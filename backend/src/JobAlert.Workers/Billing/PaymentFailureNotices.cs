using System.Globalization;
using JobAlert.Core.Email;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Billing;

/// <summary>
/// Tells a user that their payment did not go through. The webhook only stores the failed payment; this sends the email
/// afterwards, so a slow email never makes the webhook fail, and a plan is never touched by a failure.
/// </summary>
/// <remarks>
/// Same rules as <see cref="PaymentReceipts"/>: the notice is claimed (<c>failure_notice_sent_at</c> set) before it is
/// sent, so it goes out at most once; a busy provider releases the claim and it is tried again. Only failures of the last
/// <see cref="Window"/> are looked at. A user who failed several times in a row gets one email an hour, not one for each
/// attempt. A failure that no user can be found for gets no email here; the health monitor tells the admins about it.
/// </remarks>
public sealed class PaymentFailureNotices(
    AppDbContext db, IEmailSender sender, IOptions<EmailOptions> email, IConfiguration configuration, ILogger<PaymentFailureNotices> logger)
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(2);

    /// <summary>At most one notice per user in this time.</summary>
    public static readonly TimeSpan OnePerUser = TimeSpan.FromHours(1);

    private const int BatchSize = 50;

    /// <summary>Sends the notices that are due. Returns how many the provider accepted.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var options = email.Value;
        if (options.FromAddress.Length == 0 || options.MessageIdDomain.Length == 0) return 0; // email is not set up

        var since = DateTimeOffset.UtcNow - Window;
        var due = await (
            from p in db.Payments.AsNoTracking()
            where p.Status == "failed" && p.UserId != null && p.FailureNoticeSentAt == null && p.CreatedAt > since
            join u in db.Users on p.UserId equals u.Id
            orderby p.CreatedAt
            select new Failure(p.Id, u.Id, u.Email, u.FullName, p.AmountPaise, p.Currency, p.FailureReason, p.FailedAt ?? p.CreatedAt))
            .Take(BatchSize).ToListAsync(ct);

        var site = configuration["App:PublicUrl"]?.TrimEnd('/');
        var sent = 0;
        foreach (var failure in due)
        {
            var now = DateTimeOffset.UtcNow;
            var claimed = await db.Payments
                .Where(p => p.Id == failure.Id && p.FailureNoticeSentAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.FailureNoticeSentAt, now), ct);
            if (claimed == 0) continue; // another worker has it

            var recent = now - OnePerUser;
            if (await db.Payments.AnyAsync(p => p.UserId == failure.UserId && p.Id != failure.Id && p.FailureNoticeSentAt > recent, ct))
            {
                logger.LogInformation("Failed payment {PaymentId}: the user was told less than an hour ago, so no second email", failure.Id);
                continue;
            }

            var (subject, html, text) = Compose(failure, site);
            var result = await sender.SendAsync(new OutgoingEmail(
                failure.Email, failure.FullName, subject, html, text, $"{Guid.NewGuid():N}@{options.MessageIdDomain}"), ct);
            switch (result.Outcome)
            {
                case SendOutcome.Accepted:
                    sent++;
                    break;
                case SendOutcome.Transient:
                    logger.LogWarning("Failure notice for payment {PaymentId} not sent, trying again: {Error}", failure.Id, result.Error);
                    await db.Payments.Where(p => p.Id == failure.Id)
                        .ExecuteUpdateAsync(set => set.SetProperty(p => p.FailureNoticeSentAt, (DateTimeOffset?)null), ct);
                    break;
                default:
                    logger.LogError("Failure notice for payment {PaymentId} rejected: {Error}", failure.Id, result.Error);
                    break;
            }
        }
        return sent;
    }

    /// <summary>The subject, HTML and plain text of a notice. Every value from the database is HTML-encoded by <see cref="NoticeEmail"/>.</summary>
    public static (string Subject, string Html, string Text) Compose(Failure f, string? site)
    {
        var amount = f.Currency == "INR"
            ? "₹" + (f.AmountPaise / 100m).ToString(f.AmountPaise % 100 == 0 ? "N0" : "N2", CultureInfo.GetCultureInfo("en-IN"))
            : $"{f.AmountPaise / 100m:0.00} {f.Currency}";
        var name = string.IsNullOrWhiteSpace(f.FullName) ? null : f.FullName.Trim();
        var subject = $"Your Fletchwisee payment of {amount} did not go through";
        var title = name is null ? "Your payment did not go through" : $"{name}, your payment did not go through";
        var summary = "Your plan has not changed, and no plan was switched on.";
        var reason = string.IsNullOrWhiteSpace(f.Reason) ? null : f.Reason.Trim();
        var help = "If money left your account, your bank returns it on its own, usually within 5 to 7 working days. "
                   + "You can try again from your Plan page. On the payment page, enter the same email you sign in with, "
                   + "so your plan switches on by itself.";

        var rows = new List<NoticeRow> { new("Amount", amount), new("When", Day(f.At)) };
        if (reason is not null) rows.Add(new NoticeRow("Reason", reason));

        var planPage = string.IsNullOrEmpty(site) ? null : $"{site}/dashboard/plan";
        var contact = string.IsNullOrEmpty(site) ? null : $"{site}/legal/contact";
        var text = $"{title}\n{summary}\n\n"
            + string.Join("\n", rows.Select(r => $"{r.Label}: {r.Value}")) + $"\n\n{help}"
            + (planPage is null ? "" : $"\n\nTry again: {planPage}")
            + (contact is null ? "" : $"\nNeed help? {contact}") + "\n\nFletchwisee\n";

        var html = new NoticeEmail(subject, "Your payment did not go through. Your plan has not changed.", "PAYMENT")
            .Headline(NoticeTone.Warning, "Payment failed", title, summary)
            .Rows(rows)
            .Text("What now", help)
            .Button("Try again", planPage)
            .Footer("You get this because a payment for a Fletchwisee plan did not go through.", "Questions about this payment?", contact)
            .ToHtml();
        return (subject, html, text);
    }

    private static string Day(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    public sealed record Failure(
        Guid Id, Guid UserId, string Email, string? FullName, int AmountPaise, string Currency, string? Reason, DateTimeOffset At);
}
