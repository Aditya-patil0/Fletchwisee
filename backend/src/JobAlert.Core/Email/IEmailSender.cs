namespace JobAlert.Core.Email;

/// <summary>One email ready to hand to the provider.</summary>
/// <param name="MessageId">The Message-ID header value without angle brackets. Stable across retries.</param>
/// <param name="OneClickUnsubscribeUrl">
/// Sent as the List-Unsubscribe and List-Unsubscribe-Post headers (RFC 8058), so mail apps show their own
/// unsubscribe button and POST to this address. Gmail and Yahoo require it of bulk senders.
/// </param>
public sealed record OutgoingEmail(
    string ToAddress,
    string? ToName,
    string Subject,
    string HtmlBody,
    string TextBody,
    string MessageId,
    string? OneClickUnsubscribeUrl = null);

public enum SendOutcome
{
    /// <summary>The provider accepted the email.</summary>
    Accepted,

    /// <summary>Timeout, connection problem, provider busy. Worth retrying.</summary>
    Transient,

    /// <summary>The recipient or message was rejected. Retrying will not help.</summary>
    Permanent,
}

public sealed record SendResult(SendOutcome Outcome, string? Error = null)
{
    public static SendResult Accepted() => new(SendOutcome.Accepted);
    public static SendResult Transient(string error) => new(SendOutcome.Transient, error);
    public static SendResult Permanent(string error) => new(SendOutcome.Permanent, error);
}

public interface IEmailSender
{
    /// <summary>Sends one email. Never throws for provider problems; returns the outcome instead.</summary>
    Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken cancellationToken);
}
