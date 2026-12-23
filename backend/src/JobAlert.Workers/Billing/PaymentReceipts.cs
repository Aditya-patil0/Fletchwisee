using System.Globalization;
using System.Text.Json;
using JobAlert.Core.Billing;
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
                plan == null ? null : plan.Name, subscription == null ? null : subscription.CurrentPeriodEnd)
            {
                PeriodStart = subscription == null ? null : subscription.CurrentPeriodStart,
                Renews = subscription != null && !subscription.CancelAtPeriodEnd && subscription.Status == "active",
                City = u.City,
                RawPayload = p.RawPayload,
            })
            .Take(BatchSize).ToListAsync(ct);

        var site = configuration["App:PublicUrl"]?.TrimEnd('/');
        var seller = configuration.GetSection(BillingSettings.SectionName).Get<BillingSettings>() ?? new BillingSettings();
        var sent = 0;
        foreach (var receipt in due)
        {
            var now = DateTimeOffset.UtcNow;
            var claimed = await db.Payments
                .Where(p => p.Id == receipt.Id && p.ReceiptSentAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReceiptSentAt, now), ct);
            if (claimed == 0) continue; // another worker has it

            var (subject, html, text) = Compose(receipt, site, seller);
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

    /// <summary>
    /// The subject, HTML and plain text of a receipt. Every value from the database is HTML-encoded. With a GSTIN set up,
    /// the price is split into the value before tax and the GST in it.
    /// </summary>
    public static (string Subject, string Html, string Text) Compose(Receipt r, string? site, BillingSettings? seller = null)
    {
        seller ??= new BillingSettings();
        var amount = Money(r.AmountPaise, r.Currency);
        var plan = r.Plan ?? "Paid plan";
        var yearly = r.PeriodStart is { } start && r.PeriodEnd is { } stop && stop - start > TimeSpan.FromDays(40);
        var name = string.IsNullOrWhiteSpace(r.FullName) ? null : r.FullName.Trim();

        var bill = new List<NoticeRow>();
        if (seller.HasGst && r.Currency == "INR")
        {
            var gst = GstSplit.Of(r.AmountPaise);
            bill.Add(new NoticeRow("Taxable value", Money(gst.TaxablePaise, r.Currency)));
            if (seller.IsOtherState(r.City))
                bill.Add(new NoticeRow("IGST 18%", Money(gst.TaxPaise, r.Currency)));
            else
            {
                bill.Add(new NoticeRow("CGST 9%", Money(gst.CgstPaise, r.Currency)));
                bill.Add(new NoticeRow("SGST 9%", Money(gst.SgstPaise, r.Currency)));
            }
            bill.Add(new NoticeRow("Total paid", amount, Tone: NoticeTone.Good));
        }
        else
        {
            bill.Add(new NoticeRow($"{plan}, {(yearly ? "yearly" : "monthly")}", amount, Tone: NoticeTone.Good));
        }

        var details = new List<(string Label, string Value)>
        {
            ("Plan", plan),
            ("Receipt no.", ReceiptNumber(r)),
            ("Payment id", r.ProviderPaymentId),
            ("Paid on", Day(r.PaidAt)),
        };
        if (PaidWith(r.RawPayload) is { } method) details.Add(("Paid with", method));
        if (r.PeriodEnd is { } end)
        {
            details.Add(("Active till", Day(end)));
            if (r.Renews) details.Add(("Next payment", Day(end)));
        }

        var dashboard = string.IsNullOrEmpty(site) ? null : $"{site}/dashboard";
        var planPage = string.IsNullOrEmpty(site) ? null : $"{site}/dashboard/plan";
        var contact = string.IsNullOrEmpty(site) ? null : $"{site}/legal/contact";
        var confetti = string.IsNullOrEmpty(site) ? null : $"{site}/email/confetti.gif";
        var subject = $"Your Fletchwisee receipt for {amount}";
        var title = name is null ? "Congratulations!" : $"Congratulations, {name}!";
        var active = $"Your {plan} plan is active. Thank you for your payment of {amount}.";
        var autoPay = r.Renews && r.PeriodEnd is { } next
            ? $"AutoPay renews your plan on {Day(next)} for {amount}. You get a notice a day before. You can turn it off any time in your Plan page."
            : null;
        var billedBy = seller.HasGst
            ? string.Join(", ", new[] { seller.LegalName.Trim(), seller.Address.Trim() }.Where(x => x.Length > 0)) + $". GSTIN {seller.Gstin.Trim()}."
            : null;

        var text = $"{title}\n{active}\n\n"
            + string.Join("\n", bill.Select(b => $"{b.Label}: {b.Value}")) + "\n\n"
            + string.Join("\n", details.Select(l => $"{l.Label}: {l.Value}"))
            + (billedBy is null ? "" : $"\n\nBilled by {billedBy}")
            + (autoPay is null ? "" : $"\n\n{autoPay}")
            + (planPage is null ? "" : $"\n\nManage your plan: {planPage}")
            + (contact is null ? "" : $"\nQuestions about this payment: {contact}") + "\n\nFletchwisee\n";

        var html = new NoticeEmail(subject, $"{plan} is active. Receipt for {amount}.", plan.ToUpperInvariant())
            .Picture(confetti, "", 560, 120)
            .Celebrate(title, active)
            .Heading("Your bill")
            .Rows(bill)
            .Rows(details.Select(l => new NoticeRow(l.Label, l.Value)));
        if (billedBy is not null) html.Text("Billed by", billedBy);
        if (autoPay is not null) html.Text("AutoPay is on", autoPay);
        return (subject, html
            .Button("Open my dashboard", dashboard)
            .Footer("You get this because you paid for a Fletchwisee plan.", "Questions about this payment?", contact)
            .ToHtml(), text);
    }

    private static string Money(long paise, string currency) => currency == "INR"
        ? "₹" + (paise / 100m).ToString(paise % 100 == 0 ? "N0" : "N2", CultureInfo.GetCultureInfo("en-IN"))
        : $"{paise / 100m:0.00} {currency}";

    /// <summary>A short number to quote about this payment: the day it was paid and the start of its id.</summary>
    public static string ReceiptNumber(Receipt r) =>
        $"FW-{TimeZoneInfo.ConvertTime(r.PaidAt, India):yyyyMMdd}-{r.Id.ToString("N")[..6].ToUpperInvariant()}";

    /// <summary>How it was paid, from Razorpay's event: UPI, card, net banking or a wallet. Null if it does not say.</summary>
    public static string? PaidWith(string? rawPayload)
    {
        if (string.IsNullOrEmpty(rawPayload)) return null;
        try
        {
            using var document = JsonDocument.Parse(rawPayload);
            var root = document.RootElement;
            if (!root.TryGetProperty("payload", out var payload) || !payload.TryGetProperty("payment", out var payment)
                || !payment.TryGetProperty("entity", out var entity) || !entity.TryGetProperty("method", out var method)
                || method.ValueKind != JsonValueKind.String)
                return null;
            return method.GetString() switch
            {
                "upi" => "UPI",
                "card" => "Card",
                "netbanking" => "Net banking",
                "wallet" => "Wallet",
                "emandate" or "nach" => "Bank mandate",
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Day(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, India).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public sealed record Receipt(
        Guid Id, string Email, string? FullName, int AmountPaise, string Currency, DateTimeOffset PaidAt,
        string ProviderPaymentId, string? Plan, DateTimeOffset? PeriodEnd)
    {
        public DateTimeOffset? PeriodStart { get; init; }

        /// <summary>True when AutoPay will charge again at the end of the period.</summary>
        public bool Renews { get; init; }

        public string? City { get; init; }
        public string? RawPayload { get; init; }
    }
}
