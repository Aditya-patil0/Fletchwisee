namespace JobAlert.Core.Billing;

/// <summary>
/// A price that includes 18% GST, split into the value before tax and the two halves of the tax: CGST and SGST inside the
/// seller's state, or both together as IGST outside it. All amounts are in paise and add up to the price exactly.
/// </summary>
public readonly record struct GstSplit(long TaxablePaise, long CgstPaise, long SgstPaise)
{
    public const decimal Rate = 0.18m;

    public long TaxPaise => CgstPaise + SgstPaise;

    public long TotalPaise => TaxablePaise + TaxPaise;

    public static GstSplit Of(long totalPaise)
    {
        var taxable = (long)Math.Round(totalPaise / (1 + Rate), MidpointRounding.AwayFromZero);
        var tax = totalPaise - taxable;
        var cgst = (long)Math.Round(tax / 2m, MidpointRounding.AwayFromZero);
        return new GstSplit(taxable, cgst, tax - cgst);
    }
}
