namespace JobAlert.Core.Billing;

/// <summary>The payment provider (Razorpay). Faked in tests.</summary>
public interface IPaymentProvider
{
    /// <summary>
    /// Creates a monthly subscription for the user and returns its id, which the browser's checkout needs. The user's id
    /// and the plan code go into the subscription's notes, so the webhook knows who paid for what.
    /// </summary>
    /// <exception cref="PaymentProviderException">The provider refused or could not be reached.</exception>
    Task<string> CreateSubscriptionAsync(string providerPlanId, Guid userId, string planCode, CancellationToken cancellationToken);

    /// <summary>Stops renewal at the end of the paid period. The plan stays until then.</summary>
    /// <exception cref="PaymentProviderException">The provider refused or could not be reached.</exception>
    Task CancelAtPeriodEndAsync(string subscriptionId, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the subscription now, so nothing more is charged, also for one whose renewal failed and is being retried.
    /// Nothing is refunded. Used when a renewal was not paid in time or is cancelled while it is retried, and when the
    /// user deletes their account.
    /// </summary>
    /// <exception cref="PaymentProviderException">The provider refused or could not be reached.</exception>
    Task CancelNowAsync(string subscriptionId, CancellationToken cancellationToken);

    /// <summary>
    /// The subscription as the provider knows it. Used to tell one that is already over from one that could not be
    /// reached, and to find a renewal whose webhook was lost.
    /// </summary>
    /// <exception cref="PaymentProviderException">The provider refused or could not be reached.</exception>
    Task<ProviderSubscription> GetSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken);
}

/// <param name="Status">In the provider's words. For Razorpay: created, authenticated, active, pending, halted,
/// cancelled, completed, expired, paused.</param>
/// <param name="PeriodStart">Start of the period that is paid for, or null before the first payment.</param>
public record ProviderSubscription(string Status, DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd)
{
    private static readonly string[] Over = ["cancelled", "completed", "expired"];

    /// <summary>Nothing more is charged for it.</summary>
    public bool IsOver => Over.Contains(Status, StringComparer.OrdinalIgnoreCase);

    /// <summary>It was started, but the user has not paid or authorised anything yet.</summary>
    public bool IsUnpaid => Status.Equals("created", StringComparison.OrdinalIgnoreCase);

    /// <summary>It is paid for now.</summary>
    public bool IsPaid(DateTimeOffset now) => Status.Equals("active", StringComparison.OrdinalIgnoreCase) && PeriodEnd > now;
}

public class PaymentProviderException(string message, Exception? inner = null) : Exception(message, inner);
