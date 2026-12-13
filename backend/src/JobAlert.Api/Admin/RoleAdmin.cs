using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.RegularExpressions;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Jobs;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>A role with its numbers. MatchedLast24h counts the jobs first seen in the last 24 hours that match it.</summary>
public record RoleDto(
    int Id, string Name, string Slug, string[] TitleKeywords, bool IsActive, int SortOrder,
    int Followers, int MatchedLast24h, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>What a rebuild of the matches did, for jobs first seen since <see cref="Since"/>.</summary>
public record BackfillResult(int Removed, int Added, DateTimeOffset Since);

public record RoleSaved(RoleDto Role, BackfillResult? Backfill);

/// <summary>The whole role, for both add and edit. SortOrder and IsActive left out: last and active on add, unchanged on edit.</summary>
public record RoleRequest(
    [Required] string Name, [Required] string[] TitleKeywords, bool? IsActive, int? SortOrder);

public record DeletedRole(int Id, string Name);

/// <summary>
/// Adding, editing and removing the job roles users follow, and the phrases their titles are matched with.
/// When the phrases (or the active switch) change, the matches of recent jobs are rebuilt at once, so the
/// next emails already use the new phrases. Every change is audited.
/// </summary>
public sealed partial class RoleAdmin(AppDbContext db, AdminAudit audit, IConfiguration configuration)
{
    private const int MaxKeywords = 50;
    private const int MaxKeywordLength = 100;

    /// <summary>How far back matches are rebuilt: the window the prepare worker reads (<c>Prepare:CutoffHours</c>).</summary>
    private TimeSpan BackfillWindow => TimeSpan.FromHours(Math.Max(configuration.GetValue("Prepare:CutoffHours", 48), 1));

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlugCharacters();

    public async Task<List<RoleDto>> ListAsync(CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync(ct);
        return await ToDtosAsync(roles, ct);
    }

    public async Task<RoleDto?> GetAsync(int id, CancellationToken ct)
    {
        var role = await db.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        return role is null ? null : (await ToDtosAsync([role], ct))[0];
    }

    public async Task<Outcome<RoleSaved>> CreateAsync(Guid actorId, RoleRequest request, CancellationToken ct)
    {
        var (fields, problem) = await ValidateAsync(request, null, ct);
        if (problem is not null) return problem;

        var role = new JobRole
        {
            Name = fields!.Name,
            Slug = await UniqueSlugAsync(fields.Name, ct),
            TitleKeywords = fields.Keywords,
            IsActive = request.IsActive ?? true,
            SortOrder = request.SortOrder ?? (await db.Roles.Select(r => (int?)r.SortOrder).MaxAsync(ct) + 10) ?? 10,
        };
        db.Roles.Add(role);
        return await SaveAndRebuildAsync(actorId, role, "role.create", before: null, rebuild: true, ct);
    }

    public async Task<Outcome<RoleSaved>> UpdateAsync(Guid actorId, int id, RoleRequest request, CancellationToken ct)
    {
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (role is null) return NotFound();
        var (fields, problem) = await ValidateAsync(request, id, ct);
        if (problem is not null) return problem;

        var before = Snapshot(role);
        var keywordsChanged = !role.TitleKeywords.SequenceEqual(fields!.Keywords);
        var wasActive = role.IsActive;
        role.Name = fields.Name; // the slug stays, so links and saved references to it keep working
        role.TitleKeywords = fields.Keywords;
        if (request.IsActive is { } active) role.IsActive = active;
        if (request.SortOrder is { } sort) role.SortOrder = sort;
        role.UpdatedAt = DateTimeOffset.UtcNow;
        return await SaveAndRebuildAsync(actorId, role, "role.update", before, keywordsChanged || role.IsActive != wasActive, ct);
    }

    /// <summary>Rebuilds the matches of recent jobs by hand, for example after the jobs were stored by an older version.</summary>
    public async Task<Outcome<RoleSaved>> BackfillAsync(Guid actorId, int id, CancellationToken ct)
    {
        var role = await db.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (role is null) return NotFound();
        var since = DateTimeOffset.UtcNow - BackfillWindow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (removed, added) = await JobRoleMatcher.RebuildRoleAsync(db, id, since, ct);
        audit.Record(actorId, "role.backfill", "role", id, null, new { removed, added, since });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Outcome<RoleSaved>.Ok(new RoleSaved((await GetAsync(id, ct))!, new BackfillResult(removed, added, since)));
    }

    /// <summary>Users who follow a role keep it, so such a role cannot be deleted. Deactivating hides it from new choices.</summary>
    public async Task<Outcome<DeletedRole>> DeleteAsync(Guid actorId, int id, CancellationToken ct)
    {
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (role is null) return Outcome<DeletedRole>.Fail(StatusCodes.Status404NotFound, "That role does not exist.");
        var followers = await db.UserRoles.CountAsync(u => u.RoleId == id, ct);
        if (followers > 0)
            return Outcome<DeletedRole>.Fail(StatusCodes.Status409Conflict,
                $"{followers} {(followers == 1 ? "user follows" : "users follow")} {role.Name}, so it cannot be deleted. Set it to inactive instead.");

        audit.Record(actorId, "role.delete", "role", id, Snapshot(role), null);
        db.Roles.Remove(role); // the database removes its job_roles rows
        await db.SaveChangesAsync(ct);
        return Outcome<DeletedRole>.Ok(new DeletedRole(id, role.Name));
    }

    private sealed record Fields(string Name, string[] Keywords);

    /// <summary>Cleans the input and checks the rules. The name must be unique, apart from the role being edited.</summary>
    private async Task<(Fields?, Outcome<RoleSaved>?)> ValidateAsync(RoleRequest request, int? ownId, CancellationToken ct)
    {
        static (Fields?, Outcome<RoleSaved>?) Bad(int status, string title) => (null, Outcome<RoleSaved>.Fail(status, title));

        var name = Regex.Replace(request.Name.Trim(), @"\s+", " "); // "Rust  Engineer" is "Rust Engineer"
        if (name.Length is 0 or > 100) return Bad(StatusCodes.Status400BadRequest, "The name must have 1 to 100 characters.");

        // Phrases are looked for in lower case, so they are saved in lower case, without repeats.
        var keywords = request.TitleKeywords
            .Select(k => Regex.Replace(k.Trim().ToLowerInvariant(), @"\s+", " "))
            .Where(k => k.Length > 0).Distinct().ToArray();
        if (keywords.Length == 0) return Bad(StatusCodes.Status400BadRequest, "Add at least one title keyword.");
        if (keywords.Length > MaxKeywords) return Bad(StatusCodes.Status400BadRequest, $"At most {MaxKeywords} keywords are allowed.");
        if (keywords.Any(k => k.Length > MaxKeywordLength || k.Contains('\0')))
            return Bad(StatusCodes.Status400BadRequest, $"A keyword may have at most {MaxKeywordLength} characters.");

        var lowerName = name.ToLower();
        if (await db.Roles.AnyAsync(r => r.Id != ownId && r.Name.ToLower() == lowerName, ct))
            return Bad(StatusCodes.Status409Conflict, "A role with this name already exists.");
        return (new Fields(name, keywords), null);
    }

    /// <summary>"Data Engineer" becomes "data-engineer", and "data-engineer-2" if that is taken.</summary>
    private async Task<string> UniqueSlugAsync(string name, CancellationToken ct)
    {
        var baseSlug = NotSlugCharacters().Replace(name.ToLowerInvariant().Normalize(NormalizationForm.FormD), "-").Trim('-');
        if (baseSlug.Length == 0) baseSlug = "role";
        baseSlug = baseSlug[..Math.Min(baseSlug.Length, 90)].Trim('-');
        var taken = (await db.Roles.Where(r => r.Slug.StartsWith(baseSlug)).Select(r => r.Slug).ToListAsync(ct)).ToHashSet();
        if (!taken.Contains(baseSlug)) return baseSlug;
        for (var n = 2; ; n++)
            if (!taken.Contains($"{baseSlug}-{n}")) return $"{baseSlug}-{n}";
    }

    /// <summary>
    /// Saves the role and its audit entry, and rebuilds the matches of recent jobs, in one transaction: the role and
    /// its matches never disagree. A lost race on the unique name becomes the same 409 as the check before it.
    /// </summary>
    private async Task<Outcome<RoleSaved>> SaveAndRebuildAsync(
        Guid actorId, JobRole role, string action, object? before, bool rebuild, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.SaveChangesAsync(ct); // a new role gets its id here
            BackfillResult? backfill = null;
            if (rebuild)
            {
                var since = DateTimeOffset.UtcNow - BackfillWindow;
                var (removed, added) = await JobRoleMatcher.RebuildRoleAsync(db, role.Id, since, ct);
                backfill = new BackfillResult(removed, added, since);
            }
            audit.Record(actorId, action, "role", role.Id, before, new { role = Snapshot(role), backfill });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Outcome<RoleSaved>.Ok(new RoleSaved((await GetAsync(role.Id, ct))!, backfill));
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            return Outcome<RoleSaved>.Fail(StatusCodes.Status409Conflict, "A role with this name already exists.");
        }
    }

    private static Outcome<RoleSaved> NotFound() => Outcome<RoleSaved>.Fail(StatusCodes.Status404NotFound, "That role does not exist.");

    private static object Snapshot(JobRole r) => new { r.Name, r.Slug, r.TitleKeywords, r.IsActive, r.SortOrder };

    /// <summary>Adds the follower and match counts: two more queries, however many roles there are.</summary>
    private async Task<List<RoleDto>> ToDtosAsync(List<JobRole> roles, CancellationToken ct)
    {
        var ids = roles.Select(r => r.Id).ToList();
        var followers = await db.UserRoles.AsNoTracking()
            .Where(u => ids.Contains(u.RoleId))
            .GroupBy(u => u.RoleId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var since = DateTimeOffset.UtcNow.AddHours(-24);
        var matched = await (from m in db.JobRoleMatches.AsNoTracking()
                             join j in db.Jobs on m.JobId equals j.Id
                             where ids.Contains(m.RoleId) && j.FirstSeenAt >= since
                             group m by m.RoleId into g
                             select new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return roles.Select(r => new RoleDto(
            r.Id, r.Name, r.Slug, r.TitleKeywords, r.IsActive, r.SortOrder,
            followers.GetValueOrDefault(r.Id), matched.GetValueOrDefault(r.Id), r.CreatedAt, r.UpdatedAt)).ToList();
    }
}
