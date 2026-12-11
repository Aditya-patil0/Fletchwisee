using JobAlert.Core.Email;
using MailKit.Net.Smtp;

namespace JobAlert.Infrastructure.Email;

/// <summary>
/// Decides whether an SMTP failure is worth retrying. Only a 5xx rejection of the recipient is permanent.
/// Everything else (connection, timeout, login, 4xx, other 5xx) is transient, because it can be fixed
/// on our side or by waiting.
/// </summary>
public static class SmtpErrorMapper
{
    public static SendResult Map(Exception ex)
    {
        if (ex is SmtpCommandException cmd
            && cmd.ErrorCode == SmtpErrorCode.RecipientNotAccepted
            && (int)cmd.StatusCode is >= 500 and < 600)
        {
            return SendResult.Permanent($"Recipient rejected ({(int)cmd.StatusCode}): {cmd.Message}");
        }

        return SendResult.Transient($"{ex.GetType().Name}: {ex.Message}");
    }
}
