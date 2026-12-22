using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JobAlert.Api.Admin;
using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Otp;

/// <summary>Bound from the "Otp" config section.</summary>
public class OtpOptions
{
    public const string SectionName = "Otp";

    /// <summary>Minutes a code can be entered.</summary>
    public int LifetimeMinutes { get; set; } = 10;

    /// <summary>Wrong tries before a code is dead.</summary>
    public int MaxTries { get; set; } = 5;

    /// <summary>Minutes a purpose stays unlocked after a right code. This is the flag.</summary>
    public int FlagMinutes { get; set; } = 15;

    /// <summary>Seconds before the next code for the same purpose can be asked for.</summary>
    public int PauseSeconds { get; set; } = 60;

    /// <summary>Codes for one user and purpose in an hour.</summary>
    public int MaxPerHour { get; set; } = 5;
}

public record OtpSendRequest(string Purpose);

public record OtpVerifyRequest(Guid ChallengeId, string Code);

/// <param name="Email">The address the code went to, with the middle hidden.</param>
public record OtpSent(Guid ChallengeId, string Email, int ExpiresInSeconds);

public record OtpVerified(bool Verified, int AttemptsLeft);

public record OtpStatus(bool Verified, DateTimeOffset? ValidUntil);

/// <summary>
/// Emails a code, stores it (hashed), checks it, and says whether a purpose is unlocked. Used by <c>OtpController</c>
/// and, through <see cref="IsUnlockedAsync"/>, by the code that does the protected action: the server decides, the
/// app only shows the dialog. Cleanup of old rows is <c>DataCleanup</c>.
/// </summary>
public sealed class OtpService(
    AppDbContext db, IEmailSender sender, IOptions<EmailOptions> email, IOptions<OtpOptions> options, IConfiguration configuration,
    TimeProvider clock, ILogger<OtpService> logger)
{
    public const string RequiredCode = "otp_required";
    private const string NotSent = "The code could not be emailed. Check the email settings of the server (Email__Smtp__Username and Email__Smtp__Password).";
    private const string Gone = "This code does not work any more. Ask for a new one.";

    // A key of its own, so a code hash can never pass as anything else signed with Jwt:Key.
    private readonly byte[] _key = SHA256.HashData(Encoding.UTF8.GetBytes("fletchwise-otp|" + (configuration["Jwt:Key"] ?? string.Empty)));

    public async Task<Outcome<OtpSent>> SendAsync(Guid userId, string purpose, CancellationToken ct)
    {
        static Outcome<OtpSent> Fail(int status, string title) => Outcome<OtpSent>.Fail(status, title);
        var o = options.Value;

        if (!OtpPurposes.All.Contains(purpose)) return Fail(StatusCodes.Status400BadRequest, "Unknown purpose.");
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Email, u.FullName, u.Role }).SingleAsync(ct);
        if (OtpPurposes.NeedsAdmin(purpose) && user.Role != "admin")
            return Fail(StatusCodes.Status403Forbidden, "Only admins can do this.");
        var mail = email.Value;
        if (mail.FromAddress.Length == 0 || mail.MessageIdDomain.Length == 0) return Fail(StatusCodes.Status503ServiceUnavailable, NotSent);

        var now = clock.GetUtcNow();
        var hourAgo = now.AddHours(-1);
        var recent = await db.OtpChallenges.AsNoTracking()
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.CreatedAt > hourAgo)
            .Select(c => c.CreatedAt).ToListAsync(ct);
        if (recent.Count > 0 && now - recent.Max() < TimeSpan.FromSeconds(o.PauseSeconds))
            return Fail(StatusCodes.Status429TooManyRequests, "A code was sent less than a minute ago. Check your email, or wait a minute.");
        if (recent.Count >= o.MaxPerHour)
            return Fail(StatusCodes.Status429TooManyRequests, "Too many codes. Try again in an hour.");

        // A new code replaces the one waiting. The old row stays, ended, so the hourly count above sees it.
        await db.OtpChallenges
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.VerifiedAt == null && c.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.ExpiresAt, now), ct);

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var id = Guid.NewGuid();
        db.OtpChallenges.Add(new OtpChallenge
        {
            Id = id, UserId = userId, Purpose = purpose, CodeHash = Hash(id, code), AttemptsLeft = (short)o.MaxTries,
            ExpiresAt = now.AddMinutes(o.LifetimeMinutes), CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);

        const string subject = "Your Fletchwisee confirmation code";
        var use = $"Enter it in the app within {o.LifetimeMinutes} minutes. It works once.";
        const string warning = "If you did not ask for it, somebody else is using your admin session. Log out, and tell the other admins. Never give this code to anyone.";
        var html = new NoticeEmail(subject, use, "ADMIN")
            .Headline(NoticeTone.Neutral, "Your code", code, use)
            .Text("Was this not you?", warning)
            .Footer("You get this because you are an admin of Fletchwisee.")
            .ToHtml();

        var sent = false;
        try
        {
            var result = await sender.SendAsync(new OutgoingEmail(
                user.Email, user.FullName, $"[Fletchwisee] {subject}", html, $"Your code: {code}\n\n{use}\n\n{warning}\n",
                $"{Guid.NewGuid():N}@{mail.MessageIdDomain}"), ct);
            sent = result.Outcome == SendOutcome.Accepted;
            if (!sent) logger.LogError("An OTP code for {Purpose} was not sent: {Outcome} {Error}", purpose, result.Outcome, result.Error);
        }
        finally
        {
            // A code nobody got must not count against the limits or wait to be guessed.
            if (!sent) await db.OtpChallenges.Where(c => c.Id == id).ExecuteDeleteAsync(CancellationToken.None);
        }
        return sent
            ? Outcome<OtpSent>.Ok(new OtpSent(id, Mask(user.Email), o.LifetimeMinutes * 60))
            : Fail(StatusCodes.Status503ServiceUnavailable, NotSent);
    }

    /// <summary>
    /// Counts the try first, in one statement that only touches a row of this user that is still open, so two requests
    /// at once cannot get more tries. Then compares in constant time.
    /// </summary>
    public async Task<Outcome<OtpVerified>> VerifyAsync(Guid userId, Guid challengeId, string code, CancellationToken ct)
    {
        var digits = (code ?? string.Empty).Replace(" ", "");
        if (digits.Length != 6 || !digits.All(char.IsAsciiDigit))
            return Outcome<OtpVerified>.Fail(StatusCodes.Status400BadRequest, "Enter the 6 digits of the code.");

        var now = clock.GetUtcNow();
        var counted = await db.OtpChallenges
            .Where(c => c.Id == challengeId && c.UserId == userId && c.VerifiedAt == null && c.ExpiresAt > now && c.AttemptsLeft > 0)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.AttemptsLeft, c => (short)(c.AttemptsLeft - 1)), ct);
        if (counted == 0)
        {
            var exists = await db.OtpChallenges.AsNoTracking().AnyAsync(c => c.Id == challengeId && c.UserId == userId, ct);
            return Outcome<OtpVerified>.Fail(exists ? StatusCodes.Status410Gone : StatusCodes.Status404NotFound,
                exists ? Gone : "That code request does not exist. Ask for a new code.");
        }

        var row = await db.OtpChallenges.AsNoTracking().Where(c => c.Id == challengeId).Select(c => new { c.CodeHash, c.AttemptsLeft }).SingleAsync(ct);
        if (!CryptographicOperations.FixedTimeEquals(row.CodeHash, Hash(challengeId, digits)))
            return Outcome<OtpVerified>.Ok(new OtpVerified(false, row.AttemptsLeft));

        await db.OtpChallenges.Where(c => c.Id == challengeId && c.VerifiedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.VerifiedAt, now), ct);
        return Outcome<OtpVerified>.Ok(new OtpVerified(true, row.AttemptsLeft));
    }

    /// <summary>The flag: true while a code of this purpose was verified less than <see cref="OtpOptions.FlagMinutes"/> ago.</summary>
    public async Task<OtpStatus> StatusAsync(Guid userId, string purpose, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var since = now.AddMinutes(-options.Value.FlagMinutes);
        var last = await db.OtpChallenges.AsNoTracking()
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.VerifiedAt > since)
            .MaxAsync(c => c.VerifiedAt, ct);
        return last is { } at ? new OtpStatus(true, at.AddMinutes(options.Value.FlagMinutes)) : new OtpStatus(false, null);
    }

    public async Task<bool> IsUnlockedAsync(Guid userId, string purpose, CancellationToken ct) =>
        (await StatusAsync(userId, purpose, ct)).Verified;

    /// <summary>For the code that does a protected action: null when unlocked, else the 403 that makes the app ask for a code.</summary>
    public async Task<Outcome<T>?> RequireAsync<T>(Guid userId, string purpose, CancellationToken ct) =>
        await IsUnlockedAsync(userId, purpose, ct)
            ? null
            : Outcome<T>.Fail(StatusCodes.Status403Forbidden, "Confirm with the code we email you to do this.", RequiredCode);

    private byte[] Hash(Guid id, string code) => HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes($"{id:N}|{code}"));

    private static string Mask(string address)
    {
        var at = address.IndexOf('@');
        return at <= 1 ? address : address[0] + new string('*', Math.Min(at - 1, 5)) + address[at..];
    }
}
