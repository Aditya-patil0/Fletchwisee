using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace JobAlert.Api.Auth;

public enum SignInStatus { Success, Disabled, EmailInUse }

public record SignInResult(SignInStatus Status, Guid UserId = default);

/// <summary>Finds or creates the user behind a verified Google account.</summary>
public class SignInService(AppDbContext db, IOptions<AdminOptions> admin, ILogger<SignInService> logger)
{
    private const int MaxNameLength = 200;

    public async Task<SignInResult> SignInAsync(GoogleIdentity identity, CancellationToken ct)
    {
        try
        {
            return await FindOrCreateAsync(identity, ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A second request, such as a double click, created the user first. Now it can be found.
            db.ChangeTracker.Clear();
            return await FindOrCreateAsync(identity, ct);
        }
    }

    public async Task<SignInResult> SignInAsync(AppleIdentity identity, CancellationToken ct)
    {
        try
        {
            return await FindOrCreateAppleAsync(identity, ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return await FindOrCreateAppleAsync(identity, ct);
        }
    }

    private async Task<SignInResult> FindOrCreateAppleAsync(AppleIdentity identity, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var user = await db.Users.SingleOrDefaultAsync(u => u.AppleSub == identity.Subject, ct);

        if (user is null)
        {
            user = await db.Users.SingleOrDefaultAsync(u => u.Email == identity.Email && u.AppleSub == null, ct);
            if (user is null)
            {
                if (await db.Users.AnyAsync(u => u.Email == identity.Email, ct))
                    return new SignInResult(SignInStatus.EmailInUse);
                user = new User { Email = identity.Email };
                db.Users.Add(user);
            }
            user.AppleSub = identity.Subject;
        }

        if (!user.IsActive) return new SignInResult(SignInStatus.Disabled);

        if (user.Email != identity.Email)
        {
            var emailTaken = await db.Users.AnyAsync(u => u.Email == identity.Email && u.Id != user.Id, ct);
            if (emailTaken)
                logger.LogWarning("User {UserId} keeps the old email: the new Apple email belongs to another user", user.Id);
            else
                user.Email = identity.Email;
        }

        user.FullName ??= identity.Name is { Length: > MaxNameLength } name ? name[..MaxNameLength] : identity.Name;
        user.LastLoginAt = now;
        user.UpdatedAt = now;

        admin.Value.GrantRole(user, logger);

        await db.SaveChangesAsync(ct);
        return new SignInResult(SignInStatus.Success, user.Id);
    }

    private async Task<SignInResult> FindOrCreateAsync(GoogleIdentity identity, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        // Google's subject id is the login key. An email address can change or move to someone else.
        var user = await db.Users.SingleOrDefaultAsync(u => u.GoogleSub == identity.Subject, ct);
        var emailTaken = await db.Users.AnyAsync(u => u.Email == identity.Email && u.GoogleSub != identity.Subject, ct);

        if (user is null)
        {
            // An account without a Google id was made when password sign-up existed. Its owner proved the email
            // then, and Google proves it now, so Google is added to it. Never hand over another Google user's account.
            user = await db.Users.SingleOrDefaultAsync(u => u.Email == identity.Email && u.GoogleSub == null, ct);
            if (user is null)
            {
                if (emailTaken) return new SignInResult(SignInStatus.EmailInUse);
                user = new User { Email = identity.Email };
                db.Users.Add(user);
            }
            user.GoogleSub = identity.Subject;
        }

        if (!user.IsActive) return new SignInResult(SignInStatus.Disabled);

        if (user.Email != identity.Email)
        {
            if (emailTaken)
                logger.LogWarning("User {UserId} keeps the old email: the new one belongs to another user", user.Id);
            else
                user.Email = identity.Email;
        }

        // Keep a name the user may have edited; the photo always follows Google.
        user.FullName ??= identity.Name is { Length: > MaxNameLength } name ? name[..MaxNameLength] : identity.Name;
        user.AvatarUrl = identity.PictureUrl;
        user.LastLoginAt = now;
        user.UpdatedAt = now;

        admin.Value.GrantRole(user, logger);

        await db.SaveChangesAsync(ct);
        return new SignInResult(SignInStatus.Success, user.Id);
    }
}
