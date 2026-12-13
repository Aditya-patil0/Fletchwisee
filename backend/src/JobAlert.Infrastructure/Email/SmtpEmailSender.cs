using JobAlert.Core.Email;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using SendResult = JobAlert.Core.Email.SendResult;

namespace JobAlert.Infrastructure.Email;

/// <summary>
/// Sends through an SMTP relay (Brevo by default) with MailKit. All settings come from <see cref="EmailOptions"/>.
/// One connection per email for now: simple, and fast enough for the configured send rate.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;

    public SmtpEmailSender(IOptions<EmailOptions> options) => _options = options.Value;

    public async Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        MimeMessage message;
        try
        {
            message = Build(email);
        }
        catch (Exception ex) when (ex is ParseException or ArgumentException or FormatException)
        {
            return SendResult.Permanent($"Invalid email address: {ex.Message}");
        }

        var smtp = _options.Smtp;
        try
        {
            using var client = new SmtpClient { Timeout = smtp.TimeoutSec * 1000 };
            await client.ConnectAsync(smtp.Host, smtp.Port, ParseSecurity(smtp.SecureSocketOptions), cancellationToken);
            await client.AuthenticateAsync(smtp.Username, smtp.Password, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            return SendResult.Accepted();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // host shutdown: the caller puts the row back
        }
        catch (Exception ex)
        {
            return SmtpErrorMapper.Map(ex);
        }
    }

    private MimeMessage Build(OutgoingEmail email)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        message.To.Add(new MailboxAddress(email.ToName ?? string.Empty, email.ToAddress));
        message.Subject = email.Subject;
        message.MessageId = email.MessageId;
        if (email.OneClickUnsubscribeUrl is { } unsubscribe)
        {
            message.Headers.Add("List-Unsubscribe", $"<{unsubscribe}>");
            message.Headers.Add("List-Unsubscribe-Post", "List-Unsubscribe=One-Click");
        }
        message.Body = new BodyBuilder { HtmlBody = email.HtmlBody, TextBody = email.TextBody }.ToMessageBody();
        return message;
    }

    private static SecureSocketOptions ParseSecurity(string value) =>
        Enum.TryParse<SecureSocketOptions>(value, ignoreCase: true, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Email:Smtp:SecureSocketOptions '{value}' is not valid.");
}
