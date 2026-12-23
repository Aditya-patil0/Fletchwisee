using JobAlert.Core.Billing;
using JobAlert.Infrastructure.Billing;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>One plan and period: what the user pays and where it goes, in paise.</summary>
public record PaymentSplitRow(
    string Plan, string Period, long PricePaise, long TaxablePaise, long CgstPaise, long SgstPaise, long FeePaise, long KeepPaise);

/// <param name="GstCharged">True once a GSTIN is set (Billing__Gstin). Before that the tax columns only show what it would be.</param>
/// <param name="FeePaise">What Razorpay keeps of each payment, from Billing__RazorpayFeeInr.</param>
public record PaymentSplit(bool GstCharged, long FeePaise, int YearlyPriceMonths, List<PaymentSplitRow> Rows);

/// <summary>
/// For the admin's billing page: each paid plan, monthly and yearly, split into GST, Razorpay's fee and what the
/// business keeps. Prices include 18% GST; the business keeps the value before tax minus the fee.
/// </summary>
public sealed class PaymentSplitReader(AppDbContext db, IConfiguration configuration)
{
    public async Task<PaymentSplit> GetAsync(CancellationToken ct)
    {
        var settings = configuration.GetSection(BillingSettings.SectionName).Get<BillingSettings>() ?? new BillingSettings();
        var fee = (long)Math.Round(settings.RazorpayFeeInr * 100m, MidpointRounding.AwayFromZero);
        var plans = await db.Plans.AsNoTracking().Where(p => p.IsActive && p.PriceInr > 0).OrderBy(p => p.PriceInr)
            .Select(p => new { p.Name, p.PriceInr }).ToListAsync(ct);

        PaymentSplitRow Row(string name, string period, long price)
        {
            var gst = GstSplit.Of(price);
            return new PaymentSplitRow(name, period, price, gst.TaxablePaise, gst.CgstPaise, gst.SgstPaise, fee, gst.TaxablePaise - fee);
        }

        var rows = plans.Select(p => Row(p.Name, "monthly", p.PriceInr * 100L))
            .Concat(plans.Select(p => Row(p.Name, "yearly", p.PriceInr * 100L * RazorpayOptions.YearlyPriceMonths)))
            .ToList();
        return new PaymentSplit(settings.HasGst, fee, RazorpayOptions.YearlyPriceMonths, rows);
    }
}
