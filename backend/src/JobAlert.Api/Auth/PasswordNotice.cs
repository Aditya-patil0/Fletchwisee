using System.Globalization;
using JobAlert.Core.Email;
using JobAlert.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Auth;

/// <summary>Tells users by email that their password was set or changed, in case it was not them.</summary>
public class PasswordNotice(IOptions<EmailOptions> email, IEmailSender sender, ILogger<PasswordNotice> logger)
{
    /// <summary>Never throws: the password is already changed, with or without this email.</summary>
    public async Task SendAsync(string address)
    {
        if (email.Value.FromAddress.Length == 0 || email.Value.MessageIdDomain.Length == 0) return;

        var time = DateTime.UtcNow.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        var what = $"The password of your Fletchwise account was set or changed on {time} UTC.";
        const string advice = "If this was you, there is nothing to do. If not, choose \"Forgot password?\" on the sign-in page "
            + "right away. The new password signs out everyone else.";
        try
        {
            var result = await sender.SendAsync(new OutgoingEmail(
                address, null, "Your Fletchwise password was changed",
                $"<p>{what}</p>\n<p>{advice}</p>\n",
                $"{what}\n\n{advice}\n",
                $"{Guid.NewGuid():N}@{email.Value.MessageIdDomain}"), CancellationToken.None);
            if (result.Outcome != SendOutcome.Accepted)
                logger.LogError("Password notice not sent: {Outcome} {Error}", result.Outcome, result.Error);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Password notice not sent");
        }
    }
}
