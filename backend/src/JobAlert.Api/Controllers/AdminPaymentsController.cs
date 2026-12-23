using JobAlert.Api.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobAlert.Api.Controllers;

/// <summary>The payments Razorpay reported, newest first. Admins only; read-only.</summary>
[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin/payments")]
public class AdminPaymentsController(PaymentAdmin payments, PaymentSplitReader split) : ControllerBase
{
    [HttpGet]
    public Task<Page<PaymentRow>> List([FromQuery] PaymentFilter filter, CancellationToken ct) =>
        payments.ListAsync(filter, ct);

    /// <summary>Where each payment goes: GST, Razorpay's fee and what is kept, for every paid plan and period.</summary>
    [HttpGet("split")]
    public Task<PaymentSplit> Split(CancellationToken ct) => split.GetAsync(ct);
}
