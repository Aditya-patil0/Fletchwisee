using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Infrastructure.Security;
using JobAlert.Workers.Send;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Admin;

public record KeyCodeSent(string Email);

public record KeyCodeRequest(string Code);

public record ReadableKey(string Code, string? AppId, string? ApiKey);

public sealed class ApiKeyAccess(
    AppDbContext db, KeyCodes codes, ApiKeyProtector keys, IEmailSender sender, IOptions<EmailOptions> email, AdminAudit audit,
    ILogger<ApiKeyAccess> logger)
{
    private const string NotSent = "The code could not be emailed. Check the email settings of the server (Email__Smtp__Username and Email__Smtp__Password).";

    public async Task<Outcome<KeyCodeSent>> SendCodeAsync(Guid adminId, CancellationToken ct)
    {
        static Outcome<KeyCodeSent> Fail(int status, string title) => Outcome<KeyCodeSent>.Fail(status, title);

        var options = email.Value;
        if (options.FromAddress.Length == 0 || options.MessageIdDomain.Length == 0)
            return Fail(StatusCodes.Status503ServiceUnavailable, NotSent);

        var admin = await db.Users.AsNoTracking().Where(u => u.Id == adminId).Select(u => new { u.Email, u.FullName }).SingleAsync(ct);
        var (code, problem) = codes.Create(adminId);
        if (code is null) return Fail(StatusCodes.Status429TooManyRequests, problem!);

        const string subject = "Your code to view the job API keys";
        var minutes = (int)KeyCodes.Lifetime.TotalMinutes;
        var use = $"Enter it in Admin > Settings within {minutes} minutes. It works once.";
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
                admin.Email, admin.FullName, $"[Fletchwisee] {subject}", html, $"Your code: {code}\n\n{use}\n\n{warning}\n",
                $"{Guid.NewGuid():N}@{options.MessageIdDomain}"), ct);
            sent = result.Outcome == SendOutcome.Accepted;
            if (!sent) logger.LogError("The code for the job API keys was not sent: {Outcome} {Error}", result.Outcome, result.Error);
        }
        finally
        {
            if (!sent) codes.NotSent(adminId);
        }
        return sent ? Outcome<KeyCodeSent>.Ok(new KeyCodeSent(admin.Email)) : Fail(StatusCodes.Status503ServiceUnavailable, NotSent);
    }

    public async Task<Outcome<List<ReadableKey>>> ReadAsync(Guid adminId, string code, CancellationToken ct)
    {
        if (codes.Use(adminId, code) is { } problem) return Outcome<List<ReadableKey>>.Fail(StatusCodes.Status400BadRequest, problem);

        var rows = await db.JobApis.AsNoTracking()
            .Where(a => a.ApiKeyEncrypted != null || a.AppIdEncrypted != null).OrderBy(a => a.Code).ToListAsync(ct);
        audit.Record(adminId, "job-api.view-keys", "job_api", "all", null,
            new { Name = "the job APIs", Apis = rows.Select(r => JobApi.NameOf(r.Code)) });
        await db.SaveChangesAsync(ct);
        return Outcome<List<ReadableKey>>.Ok(rows.Select(r => new ReadableKey(r.Code, keys.AppId(r), keys.ApiKey(r))).ToList());
    }
}
