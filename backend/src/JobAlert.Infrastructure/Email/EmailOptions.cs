namespace JobAlert.Infrastructure.Email;

/// <summary>Email provider settings. Bound from the "Email" config section.</summary>
public class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Informational label for the provider behind the SMTP settings, for example Brevo.</summary>
    public string Provider { get; set; } = "Brevo";

    /// <summary>The From address. Must be on an authenticated sending domain.</summary>
    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "Fletchwisee";

    /// <summary>Domain used in the Message-ID header: &lt;hash@MessageIdDomain&gt;.</summary>
    public string MessageIdDomain { get; set; } = string.Empty;

    /// <summary>
    /// The secret in the Brevo webhook address (<c>/api/webhooks/brevo?key=…</c>). Brevo does not sign its calls, so
    /// this key is what proves a call comes from our Brevo account. Empty switches the webhook off.
    /// </summary>
    public string WebhookKey { get; set; } = string.Empty;

    public SmtpOptions Smtp { get; set; } = new();
}

public class SmtpOptions
{
    public string Host { get; set; } = "smtp-relay.brevo.com";
    public int Port { get; set; } = 587;

    /// <summary>A MailKit SecureSocketOptions name: None, Auto, SslOnConnect, StartTls, StartTlsWhenAvailable.</summary>
    public string SecureSocketOptions { get; set; } = "StartTls";

    /// <summary>The SMTP login (not the relay host name).</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>The SMTP key.</summary>
    public string Password { get; set; } = string.Empty;

    public int TimeoutSec { get; set; } = 30;
}
