using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobAlert.Api.Admin;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Billing;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Billing;

/// <param name="Busy">Another request is applying the same event right now; Razorpay is told to send it again later.</param>
public enum WebhookOutcome { Done, BadSignature, NotConfigured, Busy }

/// <summary>
/// Razorpay's webhook. The signature is checked first, then the event is claimed by its id in <c>webhook_events</c>, so
/// a repeat is never applied twice, and only then applied. A plan changes only here, never because the browser says so.
/// </summary>
/// <remarks>
/// <para>Every event is kept with its type, its time (Razorpay's clock), the payment it is about and what became of
/// it: <c>processed</c>, <c>ignored</c> (nothing to do, or older than what is stored) or <c>failed</c>. One that threw
/// is applied again when Razorpay delivers it again; one that stays <c>received</c> for two minutes was interrupted and
/// is also applied again.</para>
/// <para>Events can arrive in any order, so what they change is guarded by the payment's status rank and event time
/// (<see cref="PaymentStatus.Rank"/>), not by when they arrive.</para>
/// </remarks>
public sealed class RazorpayWebhook(
    AppDbContext db, PaymentEventHandlers handlers, IOptions<RazorpayOptions> options, ILogger<RazorpayWebhook> logger)
{
    /// <summary>How often an event is applied when another one changes the same rows at the same moment.</summary>
    private const int Attempts = 3;

    /// <summary>An event still "received" after this long was interrupted, and is taken again.</summary>
    private const int InterruptedAfterMinutes = 2;

    /// <summary>The signature Razorpay puts in X-Razorpay-Signature: HMAC SHA256 of the body, in hex.</summary>
    public static string Sign(string body, string secret) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

    /// <summary>The event id Razorpay sends in a header, or, without one, a hash of the body (the same body is the same event).</summary>
    public static string EventIdOf(string? header, string body) =>
        !string.IsNullOrWhiteSpace(header) && header.Trim().Length <= 100
            ? header.Trim()
            : "body-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

    public async Task<WebhookOutcome> HandleAsync(string body, string? signature, string? eventIdHeader, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsConfigured) return WebhookOutcome.NotConfigured;
        var expected = Encoding.ASCII.GetBytes(Sign(body, settings.WebhookSecret));
        var given = Encoding.ASCII.GetBytes((signature ?? "").Trim().ToLowerInvariant());
        if (!CryptographicOperations.FixedTimeEquals(expected, given)) return WebhookOutcome.BadSignature;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return WebhookOutcome.Done; // signed but not something we know
        }

        using (document)
        {
            var root = document.RootElement;
            var name = WebhookJson.Shorten(WebhookJson.Text(root, "event"), 60) ?? "unknown";
            var eventAt = WebhookJson.Unix(root, "created_at");
            var paymentId = WebhookJson.Find(root, "payload", "payment", "entity") is { } payment
                ? WebhookJson.Text(payment, "id")
                : WebhookJson.Find(root, "payload", "refund", "entity") is { } refund ? WebhookJson.Text(refund, "payment_id") : null;
            var eventId = EventIdOf(eventIdHeader, body);

            var claim = await ClaimAsync(eventId, name, eventAt, WebhookJson.Shorten(paymentId, 100), ct);
            if (claim == Claim.Repeat)
            {
                logger.LogInformation("Razorpay event {EventId} ({Event}) was already handled", eventId, name);
                return WebhookOutcome.Done;
            }
            if (claim == Claim.Busy)
            {
                logger.LogInformation("Razorpay event {EventId} ({Event}) is being applied by another request", eventId, name);
                return WebhookOutcome.Busy;
            }
            await ApplyAsync(eventId, name, root, body, eventAt, ct);
            return WebhookOutcome.Done;
        }
    }

    private enum Claim { Owned, Repeat, Busy }

    /// <summary>
    /// Takes the event by its id, so two requests with the same id never both apply it: the first insert wins (the id is the
    /// primary key), and the loser is refused. A repeat of one that was processed or ignored is refused; so is one that
    /// another request is applying at this moment. One that failed, or was interrupted for two minutes, is taken again,
    /// with a single conditional update, so only one request can take it.
    /// </summary>
    private async Task<Claim> ClaimAsync(string id, string name, DateTimeOffset? eventAt, string? paymentId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        db.WebhookEvents.Add(new WebhookEvent
        {
            Id = id, ReceivedAt = now, EventType = name, EventCreatedAt = eventAt, PaymentId = paymentId,
            Status = WebhookEventStatus.Received, Attempts = 1,
        });
        try
        {
            await db.SaveChangesAsync(ct);
            return Claim.Owned;
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            db.ChangeTracker.Clear();
        }

        var interruptedBefore = now.AddMinutes(-InterruptedAfterMinutes);
        var taken = await db.WebhookEvents
            .Where(e => e.Id == id && (e.Status == WebhookEventStatus.Failed
                || (e.Status == WebhookEventStatus.Received && e.ReceivedAt < interruptedBefore)))
            .ExecuteUpdateAsync(set => set
                .SetProperty(e => e.ReceivedAt, now)
                .SetProperty(e => e.Status, WebhookEventStatus.Received)
                .SetProperty(e => e.Attempts, e => (short)(e.Attempts + 1)), ct);
        if (taken == 1) return Claim.Owned;

        var status = await db.WebhookEvents.AsNoTracking().Where(e => e.Id == id).Select(e => e.Status).SingleOrDefaultAsync(ct);
        return status == WebhookEventStatus.Received ? Claim.Busy : Claim.Repeat;
    }

    /// <summary>
    /// Applies the event and marks it, in one save with everything it changed. If another event stored the same payment at
    /// the same moment, nothing is saved and the event is applied again. On the last attempt, or any other error, the
    /// event is marked failed and the error is thrown, so Razorpay gets a 500 and delivers it again later.
    /// </summary>
    private async Task ApplyAsync(string id, string name, JsonElement root, string body, DateTimeOffset? eventAt, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var result = await handlers.ApplyAsync(name, root, body, eventAt, ct);
                var stored = await db.WebhookEvents.SingleAsync(e => e.Id == id, ct);
                stored.Status = result.Changed ? WebhookEventStatus.Processed : WebhookEventStatus.Ignored;
                stored.Note = WebhookJson.Shorten(result.Note, 500);
                stored.ProcessedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation() && attempt < Attempts)
            {
                db.ChangeTracker.Clear();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                logger.LogError(ex, "Razorpay event {EventId} ({Event}) could not be applied", id, name);
                var note = WebhookJson.Shorten(ex.Message, 500);
                await db.WebhookEvents.Where(e => e.Id == id).ExecuteUpdateAsync(set => set
                    .SetProperty(e => e.Status, WebhookEventStatus.Failed)
                    .SetProperty(e => e.Note, note), CancellationToken.None);
                throw;
            }
        }
    }
}
