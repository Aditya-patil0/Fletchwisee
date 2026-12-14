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
    /// Nothing is refunded. Used when the user deletes their account.
    /// </summary>
    /// <exception cref="PaymentProviderException">The provider refused or could not be reached.</exception>
    Task CancelNowAsync(string subscriptionId, CancellationToken cancellationToken);

    /// <summary>
    /// The subscription's status at the provider, in the provider's words (for Razorpay: created, authenticated, active,
    /// pending, halted, cancelled, completed, expired, paused). Used to tell a subscription that is already over from one
    /// that could not be reached.
    /// </summary>
    /// <exception cref="PaymentProviderException">The provider refused or could not be reached.</exception>
    Task<string> GetStatusAsync(string subscriptionId, CancellationToken cancellationToken);
}

public class PaymentProviderException(string message, Exception? inner = null) : Exception(message, inner);
