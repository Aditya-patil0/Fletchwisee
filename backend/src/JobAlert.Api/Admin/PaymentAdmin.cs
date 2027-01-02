using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>
/// One payment as admins see it. <see cref="UserId"/> and <see cref="User"/> are null for a payment that could not be
/// matched to a user; <see cref="Email"/> is then the payer's email, which is what an admin looks it up by.
/// <see cref="Plan"/> is the plan code of the subscription the payment belongs to, if it is known.
/// </summary>
public record PaymentRow(
    Guid Id, DateTimeOffset At, Guid? UserId, string? User, string? Email, int AmountPaise, string Currency,
    string Status, string? Plan, string ProviderPaymentId, string? ProviderSubscriptionId, string? FailureReason = null);

/// <param name="Status">captured, review, failed, partially_refunded or refunded. Empty means all.</param>
public record PaymentFilter(string? Status, int? Page, int? PageSize);

/// <summary>Every payment Razorpay reported, newest first. Two queries per page, whatever the number of payments.</summary>
public sealed class PaymentAdmin(AppDbContext db)
{
    public async Task<Page<PaymentRow>> ListAsync(PaymentFilter filter, CancellationToken ct)
    {
        var query = db.Payments.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(p => p.Status == filter.Status);

        var total = await query.CountAsync(ct);
        var (skip, take) = Paging.Range(filter.Page, filter.PageSize);
        var rows = await (
            from p in query
            join u in db.Users on p.UserId equals u.Id into users
            from user in users.DefaultIfEmpty()
            join s in db.Subscriptions on p.SubscriptionId equals s.Id into subscriptions
            from subscription in subscriptions.DefaultIfEmpty()
            join pl in db.Plans on subscription.PlanId equals pl.Id into plans
            from plan in plans.DefaultIfEmpty()
            // A payment is listed by when it was paid; one the provider sent without a time, by when it was stored.
            orderby (p.PaidAt ?? p.CreatedAt) descending, p.Id
            select new PaymentRow(
                p.Id, p.PaidAt ?? p.CreatedAt, p.UserId, user == null ? null : user.FullName ?? user.Email,
                user == null ? p.Email : user.Email, p.AmountPaise, p.Currency, p.Status,
                plan == null ? null : plan.Code, p.ProviderPaymentId, p.ProviderSubscriptionId, p.FailureReason))
            .Skip(skip).Take(take).ToListAsync(ct);

        return new Page<PaymentRow>(rows, total);
    }
}
