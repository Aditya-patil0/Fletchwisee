using System.Text.Json.Serialization;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Email;

/// <summary>One event of a Brevo transactional webhook. Brevo sends more fields; only these are read.</summary>
public sealed record BrevoEvent(
    [property: JsonPropertyName("event")] string? Event,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("message-id")] string? MessageId);

/// <summary>What the webhook did with one event, for the log and the tests.</summary>
public enum BrevoOutcome { Bounced, Complained, Unsubscribed, Ignored, NotFound }

/// <summary>
/// Records what Brevo reports after an email left: a hard bounce, a spam complaint, or an unsubscribe in Brevo's own
/// pages. Everything else (delivered, opened, soft bounces that Brevo retries itself) is ignored.
/// </summary>
/// <remarks>
/// The delivery is found by its Message-ID, which the send worker sets and stores in provider_message_id. Only a "sent"
/// email changes status, so the same event twice changes nothing. A complaint or an unsubscribe also unsubscribes the
/// user, found by the delivery or else by the email address: they do not want our emails, whichever email it was.
/// An address that does not exist pauses the user's alerts, because sending to it every day harms the reputation of
/// our own address. The user sees them paused on the dashboard, and switching them on tries again.
/// </remarks>
public sealed class BrevoEvents(AppDbContext db, ILogger<BrevoEvents> logger)
{
    // "hard_bounce": the address does not exist. "invalid_email" and "blocked": Brevo refused to send it.
    private static readonly string[] BounceEvents = ["hard_bounce", "invalid_email", "blocked"];

    // Not "blocked": Brevo also sends that for a problem on our side, which must not pause everyone's alerts.
    private static readonly string[] DeadAddressEvents = ["hard_bounce", "invalid_email"];

    public async Task<BrevoOutcome> HandleAsync(BrevoEvent e, CancellationToken ct)
    {
        var kind = e.Event?.Trim().ToLowerInvariant();
        var isBounce = kind is not null && BounceEvents.Contains(kind);
        var isComplaint = kind == "spam";
        var isUnsubscribe = kind == "unsubscribed";
        if (!isBounce && !isComplaint && !isUnsubscribe) return BrevoOutcome.Ignored;

        // Brevo writes the Message-ID with angle brackets; it is stored without.
        var messageId = e.MessageId?.Trim().Trim('<', '>');
        var delivery = string.IsNullOrEmpty(messageId)
            ? null
            : await db.EmailDeliveries.AsNoTracking()
                .Where(d => d.ProviderMessageId == messageId)
                .Select(d => new { d.Id, d.UserId })
                .FirstOrDefaultAsync(ct);

        if (isBounce || isComplaint)
        {
            if (delivery is null)
            {
                logger.LogWarning("Brevo {Event} for an unknown Message-ID {MessageId}", kind, messageId);
                if (isBounce) return BrevoOutcome.NotFound;
            }
            else
            {
                var status = isBounce ? "bounced" : "complained";
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var marked = await db.EmailDeliveries.Where(d => d.Id == delivery.Id && d.Status == "sent")
                    .ExecuteUpdateAsync(set => set.SetProperty(d => d.Status, status)
                        .SetProperty(d => d.Error, $"Brevo: {kind}"), ct);
                // Only the first time: the same event again must not undo the user switching their alerts back on.
                if (marked > 0 && DeadAddressEvents.Contains(kind))
                {
                    await db.Users.Where(u => u.Id == delivery.UserId && u.AlertsEnabled).ExecuteUpdateAsync(set => set
                        .SetProperty(u => u.AlertsEnabled, false)
                        .SetProperty(u => u.UpdatedAt, DateTimeOffset.UtcNow), ct);
                    logger.LogInformation("Brevo {Event}: the alerts of a user were paused", kind);
                }
                await tx.CommitAsync(ct);
            }
            if (isBounce) return BrevoOutcome.Bounced;
        }

        // A complaint or an unsubscribe: stop all alert emails to this person.
        var email = e.Email?.Trim().ToLowerInvariant();
        var users = delivery is not null
            ? db.Users.Where(u => u.Id == delivery.UserId)
            : string.IsNullOrEmpty(email) ? null : db.Users.Where(u => u.Email == email);
        if (users is null) return BrevoOutcome.NotFound;
        var changed = await users.Where(u => u.UnsubscribedAt == null).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.UnsubscribedAt, DateTimeOffset.UtcNow)
            .SetProperty(u => u.UpdatedAt, DateTimeOffset.UtcNow), ct);
        if (changed > 0) logger.LogInformation("Brevo {Event}: a user was unsubscribed", kind);
        return isComplaint ? BrevoOutcome.Complained : BrevoOutcome.Unsubscribed;
    }
}
