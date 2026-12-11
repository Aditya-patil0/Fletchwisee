using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace JobAlert.Api.Auth;

public enum PasswordStatus { Success, InvalidLink, Disabled, NeedsUsername, UsernameTaken, WrongPassword, TooManyAttempts, NeedsRecentSignIn }

/// <param name="ChangedFor">The email of an existing user whose password was set or changed, to let them know.</param>
public record PasswordResult(PasswordStatus Status, Guid UserId = default, string? ChangedFor = null);

/// <summary>
/// A hash that no password matches. Checked when there is no such user, so the answer takes as long as for a real
/// one. Program.cs creates it at startup, so that the first such request is not slower than the others.
/// </summary>
public class DummyPassword(IPasswordHasher<User> hasher)
{
    public string Hash { get; } = hasher.HashPassword(new User(), Guid.NewGuid().ToString());
}

/// <summary>Signing in with an email or username and a password, and choosing that password.</summary>
public class PasswordService(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    AttemptLimiter limiter,
    DummyPassword dummy,
    PasswordLinks links,
    IOptions<AdminOptions> admin,
    ILogger<PasswordService> logger)
{
    /// <summary>How long after a Google sign-in a first password can be set without the emailed link.</summary>
    public static readonly TimeSpan RecentSignIn = TimeSpan.FromMinutes(10);

    /// <param name="login">Email or username.</param>
    /// <param name="client">The address of the client, see <see cref="ClientAddress"/>.</param>
    public async Task<PasswordResult> SignInAsync(string login, string password, string client, CancellationToken ct)
    {
        login = login.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == login || u.Username == login, ct);
        // By user, so switching between the email and the username gives no extra guesses.
        var account = user?.Id.ToString() ?? login;
        if (!limiter.MayTryPassword(account, client)) return new(PasswordStatus.TooManyAttempts);

        var isCorrect = hasher.VerifyHashedPassword(user ?? new User(), user?.PasswordHash ?? dummy.Hash, password)
            != PasswordVerificationResult.Failed;
        if (user?.PasswordHash is null || !isCorrect)
        {
            limiter.CountWrongPassword(account, client);
            return new(PasswordStatus.WrongPassword);
        }
        // Only said after the right password, so others cannot find out who is disabled.
        if (!user.IsActive) return new(PasswordStatus.Disabled);

        RecordSignIn(user);
        await db.SaveChangesAsync(ct);
        return new(PasswordStatus.Success, user.Id);
    }

    /// <summary>
    /// Emails a link to choose a password. Returns false if email does not work. Says nothing else, because the
    /// answer must not show whether the address has an account.
    /// </summary>
    public async Task<bool> SendLinkAsync(string email, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user is { IsActive: false } || !limiter.AllowLink(email)) return true;
        return await links.SendAsync(email, user, ct);
    }

    /// <summary>What the link is for, or null if it is invalid, expired or already used.</summary>
    public async Task<(string Email, User? User)?> ReadLinkAsync(string token, CancellationToken ct)
    {
        if (await links.ReadAsync(token) is not { } link) return null;
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == link.Email, ct);
        return PasswordLinks.Stamp(user) == link.Stamp ? (link.Email, user) : null;
    }

    /// <summary>
    /// Sets the password with an emailed link. Creates the account if there is none yet; that needs a username.
    /// </summary>
    public async Task<PasswordResult> SetWithLinkAsync(
        string token, string password, string? username, string? fullName, CancellationToken ct)
    {
        if (await ReadLinkAsync(token, ct) is not { } link) return new(PasswordStatus.InvalidLink);

        var user = link.User;
        var isNew = user is null;
        if (user is null)
        {
            if (username is null) return new(PasswordStatus.NeedsUsername);
            user = new User { Email = link.Email, FullName = fullName };
            db.Users.Add(user);
        }
        else if (!user.IsActive)
        {
            return new(PasswordStatus.Disabled);
        }

        // An existing username is not changed here: the link is for the password.
        user.Username ??= username;
        SetPassword(user, password);
        RecordSignIn(user);
        return await SaveAsync(user, notify: !isNew, ct);
    }

    /// <summary>
    /// Sets or changes the password of a signed-in user, who must give the current one. Someone who signed up with
    /// Google has none yet. A session alone is not enough for them, because it may be stolen and a password would
    /// outlive it: they must have just signed in with Google. Later they can use the emailed link.
    /// </summary>
    /// <param name="sessionStart">Without a password, sessions are only started by Google sign-in.</param>
    /// <param name="client">The address of the client, see <see cref="ClientAddress"/>.</param>
    public async Task<PasswordResult> ChangeAsync(
        Guid userId, DateTimeOffset sessionStart, string? currentPassword, string newPassword, string? username,
        string client, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        if (user.PasswordHash is null)
        {
            if (DateTimeOffset.UtcNow - sessionStart > RecentSignIn) return new(PasswordStatus.NeedsRecentSignIn);
        }
        else
        {
            var account = user.Id.ToString();
            if (!limiter.MayTryPassword(account, client)) return new(PasswordStatus.TooManyAttempts);
            if (currentPassword is null
                || hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            {
                limiter.CountWrongPassword(account, client);
                return new(PasswordStatus.WrongPassword);
            }
        }

        user.Username ??= username;
        SetPassword(user, newPassword);
        return await SaveAsync(user, notify: true, ct);
    }

    private void SetPassword(User user, string password)
    {
        user.PasswordHash = hasher.HashPassword(user, password);
        // Ends every session that started earlier, see AuthSetup.
        user.PasswordChangedAt = DateTimeOffset.UtcNow;
        user.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private void RecordSignIn(User user)
    {
        user.LastLoginAt = DateTimeOffset.UtcNow;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        admin.Value.GrantRole(user, logger);
    }

    private async Task<PasswordResult> SaveAsync(User user, bool notify, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return new(PasswordStatus.Success, user.Id, notify ? user.Email : null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            // Otherwise the email: the same link was used twice at the same time, and the other request won.
            return new(unique.ConstraintName == "ix_users_username" ? PasswordStatus.UsernameTaken : PasswordStatus.InvalidLink);
        }
    }
}
