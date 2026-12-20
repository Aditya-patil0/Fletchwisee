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
/// Emails the user a receipt for each payment applied to their plan. Razorpay's webhook only stores the payment; this
/// sends the receipts afterwards, so a slow or failing email never makes the webhook fail.
/// </summary>
/// <remarks>
/// A receipt is claimed (<c>receipt_sent_at</c> set) before it is sent, so two workers never send the same one. A
/// receipt whose send failed for a reason worth retrying is released and tried again on the next run; a rejected one,
/// or one lost to a crash between the claim and the send, is not sent again. Only payments from the last
/// <see cref="Window"/> are looked at, so a long outage does not send a pile of old receipts. Receipts are not
/// counted in <c>Send:DailyLimit</c>.
/// </remarks>
public sealed class PaymentReceipts(
    AppDbContext db, IEmailSender sender, IOptions<EmailOptions> email, IConfiguration configuration, ILogger<PaymentReceipts> logger)
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(2);
    private const int BatchSize = 50;
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    /// <summary>Sends the receipts that are due. Returns how many the provider accepted.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var options = email.Value;
        if (options.FromAddress.Length == 0 || options.MessageIdDomain.Length == 0) return 0; // email is not set up

        var since = DateTimeOffset.UtcNow - Window;
        var due = await (
            from p in db.Payments.AsNoTracking()
            where p.Status == "captured" && p.UserId != null && p.ReceiptSentAt == null && p.CreatedAt > since
            join u in db.Users on p.UserId equals u.Id
            join s in db.Subscriptions on p.SubscriptionId equals s.Id into subscriptions
            from subscription in subscriptions.DefaultIfEmpty()
            join pl in db.Plans on subscription.PlanId equals pl.Id into plans
            from plan in plans.DefaultIfEmpty()
            orderby p.CreatedAt
            select new Receipt(
                p.Id, u.Email, u.FullName, p.AmountPaise, p.Currency, p.PaidAt ?? p.CreatedAt, p.ProviderPaymentId,
                plan == null ? null : plan.Name, subscription == null ? null : subscription.CurrentPeriodEnd))
            .Take(BatchSize).ToListAsync(ct);

        var site = configuration["App:PublicUrl"]?.TrimEnd('/');
        var sent = 0;
        foreach (var receipt in due)
        {
            var now = DateTimeOffset.UtcNow;
            var claimed = await db.Payments
                .Where(p => p.Id == receipt.Id && p.ReceiptSentAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReceiptSentAt, now), ct);
            if (claimed == 0) continue; // another worker has it

            var (subject, html, text) = Compose(receipt, site);
            var result = await sender.SendAsync(new OutgoingEmail(
                receipt.Email, receipt.FullName, subject, html, text, $"{Guid.NewGuid():N}@{options.MessageIdDomain}"), ct);
            switch (result.Outcome)
            {
                case SendOutcome.Accepted:
                    sent++;
                    break;
                case SendOutcome.Transient:
                    logger.LogWarning("Receipt for payment {PaymentId} not sent, trying again: {Error}", receipt.Id, result.Error);
                    await db.Payments.Where(p => p.Id == receipt.Id)
                        .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReceiptSentAt, (DateTimeOffset?)null), ct);
                    break;
                default:
                    logger.LogError("Receipt for payment {PaymentId} rejected: {Error}", receipt.Id, result.Error);
                    break;
            }
        }
        return sent;
    }

    /// <summary>The subject, HTML and plain text of a receipt. Every value from the database is HTML-encoded.</summary>
    internal static (string Subject, string Html, string Text) Compose(Receipt r, string? site)
    {
        var amount = r.Currency == "INR"
            ? "₹" + (r.AmountPaise / 100m).ToString(r.AmountPaise % 100 == 0 ? "N0" : "N2", CultureInfo.GetCultureInfo("en-IN"))
            : $"{r.AmountPaise / 100m:0.00} {r.Currency}";
        var lines = new List<(string Label, string Value)>
        {
            ("Amount", amount),
            ("Plan", r.Plan ?? "Paid plan"),
            ("Paid on", Day(r.PaidAt)),
        };
        if (r.PeriodEnd is { } end) lines.Add(("Renews on", Day(end)));
        lines.Add(("Payment id", r.ProviderPaymentId));

        var greeting = string.IsNullOrWhiteSpace(r.FullName) ? "Hi," : $"Hi {r.FullName.Trim()},";
        var intro = "thank you for your payment. Here is your receipt.";
        var dashboard = string.IsNullOrEmpty(site) ? null : $"{site}/dashboard/plan";
        var contact = string.IsNullOrEmpty(site) ? null : $"{site}/legal/contact";
        var subject = $"Your Fletchwisee receipt for {amount}";

        var text = $"{greeting} {intro}\n\n" + string.Join("\n", lines.Select(l => $"{l.Label}: {l.Value}"))
            + (dashboard is null ? "" : $"\n\nManage your plan: {dashboard}")
            + (contact is null ? "" : $"\nQuestions about this payment: {contact}") + "\n\nFletchwisee\n";
        var html = new NoticeEmail(subject, $"{r.Plan ?? "Paid plan"}, paid on {Day(r.PaidAt)}", "RECEIPT")
            .Headline(NoticeTone.Good, "Payment received", amount, $"{greeting} {intro}")
            .Rows(lines.Skip(1).Select(l => new NoticeRow(l.Label, l.Value))) // the amount is the title
            .Button("Manage your plan", dashboard)
            .Footer("You get this because you paid for a Fletchwisee plan.", "Questions about this payment?", contact)
            .ToHtml();
        return (subject, html, text);
    }

    private static string Day(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, India).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    internal sealed record Receipt(
        Guid Id, string Email, string? FullName, int AmountPaise, string Currency, DateTimeOffset PaidAt,
        string ProviderPaymentId, string? Plan, DateTimeOffset? PeriodEnd);
}
