namespace JobAlert.Core.Billing;

/// <summary>
/// The seller's tax details for receipts, from the Billing section of the configuration. GST is shown only once
/// <see cref="Gstin"/> is set; <see cref="RazorpayFeeInr"/> is what Razorpay keeps of each payment, for the admin page.
/// </summary>
public class BillingSettings
{
    public const string SectionName = "Billing";

    public string Gstin { get; set; } = string.Empty;
    public string LegalName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;

    /// <summary>The state the business is registered in, for example Maharashtra.</summary>
    public string State { get; set; } = string.Empty;

    public decimal RazorpayFeeInr { get; set; } = 4m;

    public bool HasGst => Gstin.Trim().Length == 15;

    /// <summary>
    /// True when the buyer is outside the seller's state, so the tax is IGST. A buyer whose state is not known is
    /// taxed as inside it, as the law says for a supply whose place is not known.
    /// </summary>
    public bool IsOtherState(string? buyerCity)
    {
        if (string.IsNullOrWhiteSpace(buyerCity) || State.Trim().Length == 0) return false;
        if (buyerCity.Contains(State.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        return IndianStates.Any(s => buyerCity.Contains(s, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] IndianStates =
    [
        "Andhra Pradesh", "Arunachal Pradesh", "Assam", "Bihar", "Chhattisgarh", "Goa", "Gujarat", "Haryana",
        "Himachal Pradesh", "Jharkhand", "Karnataka", "Kerala", "Madhya Pradesh", "Maharashtra", "Manipur", "Meghalaya",
        "Mizoram", "Nagaland", "Odisha", "Punjab", "Rajasthan", "Sikkim", "Tamil Nadu", "Telangana", "Tripura",
        "Uttar Pradesh", "Uttarakhand", "West Bengal", "Delhi", "Jammu and Kashmir", "Ladakh", "Puducherry", "Chandigarh",
        "Andaman and Nicobar", "Dadra and Nagar Haveli", "Daman and Diu", "Lakshadweep",
    ];
}
