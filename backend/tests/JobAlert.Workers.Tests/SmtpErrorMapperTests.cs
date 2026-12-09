using JobAlert.Core.Email;
using JobAlert.Infrastructure.Email;
using MailKit.Net.Smtp;
using MimeKit;

namespace JobAlert.Workers.Tests;

public class SmtpErrorMapperTests
{
    private static SmtpCommandException Command(SmtpErrorCode code, SmtpStatusCode status) =>
        new(code, status, new MailboxAddress("x", "x@example.com"), "boom");

    [Fact]
    public void Recipient_rejected_with_5xx_is_permanent()
    {
        var r = SmtpErrorMapper.Map(Command(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable));
        Assert.Equal(SendOutcome.Permanent, r.Outcome);
    }

    [Fact]
    public void Recipient_rejected_with_4xx_is_transient()
    {
        var r = SmtpErrorMapper.Map(Command(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxBusy));
        Assert.Equal(SendOutcome.Transient, r.Outcome);
    }

    [Fact]
    public void Other_smtp_errors_connection_errors_and_timeouts_are_transient()
    {
        Assert.Equal(SendOutcome.Transient,
            SmtpErrorMapper.Map(Command(SmtpErrorCode.SenderNotAccepted, SmtpStatusCode.MailboxUnavailable)).Outcome);
        Assert.Equal(SendOutcome.Transient, SmtpErrorMapper.Map(new TimeoutException("slow")).Outcome);
        Assert.Equal(SendOutcome.Transient, SmtpErrorMapper.Map(new System.Net.Sockets.SocketException()).Outcome);
    }
}
