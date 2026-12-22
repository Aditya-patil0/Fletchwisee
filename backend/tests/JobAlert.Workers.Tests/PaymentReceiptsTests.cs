using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>The receipt emailed to a user after a payment is applied to their plan.</summary>
[Collection(PostgresCollection.Name)]
public class PaymentReceiptsTests(PostgresFixture pg)
{
    private sealed class FakeSender(SendOutcome outcome = SendOutcome.Accepted) : IEmailSender
    {
        public List<OutgoingEmail> Sent { get; } = [];
        public SendOutcome Outcome { get; set; } = outcome;

        public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct)
        {
            Sent.Add(email);
            return Task.FromResult(Outcome switch
            {
                SendOutcome.Accepted => SendResult.Accepted(),
                SendOutcome.Transient => SendResult.Transient("busy"),
                _ => SendResult.Permanent("rejected"),
            });
        }
    }

    private static PaymentReceipts Receipts(AppDbContext db, FakeSender sender, string from = "billing@example.com") =>
        new(db, sender,
            Options.Create(new EmailOptions { FromAddress = from, MessageIdDomain = "example.com" }),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["App:PublicUrl"] = "https://fletchwisee.example/" }).Build(),
            NullLogger<PaymentReceipts>.Instance);

    /// <summary>Ravi paid for Pro; one payment is waiting for review and one is from before the receipt window.</summary>
    private async Task<AppDbContext> SetUpAsync()
    {
        var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        var now = DateTimeOffset.UtcNow;
        var user = db.Users.Add(new User { Id = Guid.NewGuid(), GoogleSub = "r", Email = "ravi@example.com", FullName = "Ravi <Kumar>" }).Entity;
        var subscription = db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(), UserId = user.Id, PlanId = 2, Status = "active", ProviderSubscriptionId = "sub_1",
            CurrentPeriodStart = now, CurrentPeriodEnd = new DateTimeOffset(2027, 1, 14, 0, 0, 0, TimeSpan.Zero),
        }).Entity;
        db.Payments.AddRange(
            new Payment { Id = Guid.NewGuid(), UserId = user.Id, SubscriptionId = subscription.Id, ProviderPaymentId = "pay_new", AmountPaise = 39900, Status = "captured", PaidAt = new DateTimeOffset(2026, 12, 14, 4, 0, 0, TimeSpan.Zero), CreatedAt = now },
            new Payment { Id = Guid.NewGuid(), Email = "stranger@example.com", ProviderPaymentId = "pay_review", AmountPaise = 79900, Status = "review", CreatedAt = now },
            new Payment { Id = Guid.NewGuid(), UserId = user.Id, SubscriptionId = subscription.Id, ProviderPaymentId = "pay_old", AmountPaise = 39900, Status = "captured", CreatedAt = now.AddDays(-3) });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Sends_one_receipt_for_a_new_captured_payment_and_never_twice()
    {
        await using var db = await SetUpAsync();
        var sender = new FakeSender();

        Assert.Equal(1, await Receipts(db, sender).RunAsync(default));
        var email = Assert.Single(sender.Sent);
        Assert.Equal("ravi@example.com", email.ToAddress);
        Assert.Equal("Your Fletchwisee receipt for ₹399", email.Subject);
        Assert.Contains("Plan: Pro", email.TextBody);
        Assert.Contains("Paid on: 14 Dec 2026", email.TextBody);
        Assert.Contains("Active till: 14 Jan 2027", email.TextBody);
        Assert.Contains("Next payment: 14 Jan 2027", email.TextBody);
        Assert.Contains("AutoPay renews your plan on 14 Jan 2027", email.TextBody);
        Assert.DoesNotContain("GST", email.TextBody); // no GSTIN is set up
        Assert.Contains("Payment id: pay_new", email.TextBody);
        Assert.Contains("https://fletchwisee.example/dashboard/plan", email.TextBody);
        Assert.Contains("Congratulations, Ravi &lt;Kumar&gt;!", email.HtmlBody); // names are encoded
        Assert.Contains("Your bill", email.HtmlBody);
        Assert.Contains("₹399", email.HtmlBody);
        Assert.Contains("src=\"https://fletchwisee.example/email/confetti.gif\"", email.HtmlBody);
        Assert.Contains("href=\"https://fletchwisee.example/dashboard\"", email.HtmlBody);
        Assert.Contains("href=\"https://fletchwisee.example/legal/contact\"", email.HtmlBody);
        Assert.DoesNotContain("{{", email.HtmlBody);

        Assert.Equal(0, await Receipts(db, sender).RunAsync(default));
        Assert.Single(sender.Sent);
        Assert.NotNull((await db.Payments.AsNoTracking().SingleAsync(p => p.ProviderPaymentId == "pay_new")).ReceiptSentAt);
    }

    [Fact]
    public async Task A_busy_provider_is_tried_again_and_a_rejected_receipt_is_not()
    {
        await using var db = await SetUpAsync();
        var sender = new FakeSender(SendOutcome.Transient);
        Assert.Equal(0, await Receipts(db, sender).RunAsync(default));
        Assert.Null((await db.Payments.AsNoTracking().SingleAsync(p => p.ProviderPaymentId == "pay_new")).ReceiptSentAt);

        sender.Outcome = SendOutcome.Permanent;
        Assert.Equal(0, await Receipts(db, sender).RunAsync(default));
        sender.Outcome = SendOutcome.Accepted;
        Assert.Equal(0, await Receipts(db, sender).RunAsync(default));
        Assert.Equal(2, sender.Sent.Count);
    }

    [Fact]
    public async Task Sends_nothing_while_email_is_not_set_up()
    {
        await using var db = await SetUpAsync();
        var sender = new FakeSender();
        Assert.Equal(0, await Receipts(db, sender, from: "").RunAsync(default));
        Assert.Empty(sender.Sent);
        Assert.Null((await db.Payments.AsNoTracking().SingleAsync(p => p.ProviderPaymentId == "pay_new")).ReceiptSentAt);
    }

    private static PaymentReceipts.Receipt Paid(int paise, string? city = null, string? raw = null) =>
        new(Guid.Parse("1a2b3c4d-0000-0000-0000-000000000000"), "ravi@example.com", "Ravi", paise, "INR",
            new DateTimeOffset(2026, 12, 14, 4, 0, 0, TimeSpan.Zero), "pay_1", "Premium", new DateTimeOffset(2027, 1, 14, 4, 0, 0, TimeSpan.Zero))
        {
            PeriodStart = new DateTimeOffset(2026, 12, 14, 4, 0, 0, TimeSpan.Zero), Renews = true, City = city, RawPayload = raw,
        };

    private static readonly JobAlert.Core.Billing.BillingSettings Seller = new()
    {
        Gstin = "27ABCDE1234F1Z5", LegalName = "Fletchwisee", Address = "Pune, Maharashtra", State = "Maharashtra",
    };

    [Theory]
    [InlineData(39900, 33814, 3043, 3043)]
    [InlineData(79900, 67712, 6094, 6094)]
    [InlineData(399000, 338136, 30432, 30432)]
    [InlineData(799000, 677119, 60941, 60940)]
    public void Gst_is_split_out_of_the_price_and_adds_up_to_it(long total, long taxable, long cgst, long sgst)
    {
        var split = JobAlert.Core.Billing.GstSplit.Of(total);
        Assert.Equal((taxable, cgst, sgst, total), (split.TaxablePaise, split.CgstPaise, split.SgstPaise, split.TotalPaise));
    }

    [Fact]
    public void With_a_gstin_the_bill_shows_cgst_and_sgst_inside_the_state_and_igst_outside()
    {
        var (_, html, text) = PaymentReceipts.Compose(Paid(79900, "Pune, Maharashtra"), "https://fletchwisee.example", Seller);
        Assert.Contains("Taxable value: ₹677.12", text);
        Assert.Contains("CGST 9%: ₹60.94", text);
        Assert.Contains("SGST 9%: ₹60.94", text);
        Assert.Contains("Total paid: ₹799", text);
        Assert.Contains("GSTIN 27ABCDE1234F1Z5", text);
        Assert.Contains("Receipt no.: FW-20261214-1A2B3C", text);
        Assert.Contains("PREMIUM", html);

        var (_, _, other) = PaymentReceipts.Compose(Paid(79900, "Bengaluru, Karnataka"), "https://fletchwisee.example", Seller);
        Assert.Contains("IGST 18%: ₹121.88", other);
        Assert.DoesNotContain("CGST", other);

        var (_, _, unknown) = PaymentReceipts.Compose(Paid(79900), "https://fletchwisee.example", Seller);
        Assert.Contains("CGST 9%: ₹60.94", unknown);
    }

    [Fact]
    public void Says_how_it_was_paid_when_razorpay_does()
    {
        const string upi = """{"payload":{"payment":{"entity":{"id":"pay_1","method":"upi"}}}}""";
        Assert.Contains("Paid with: UPI", PaymentReceipts.Compose(Paid(79900, raw: upi), null).Text);
        Assert.DoesNotContain("Paid with", PaymentReceipts.Compose(Paid(79900, raw: "not json"), null).Text);
        Assert.Contains("Premium, monthly: ₹799", PaymentReceipts.Compose(Paid(79900), null).Text);
    }
}
