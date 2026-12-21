using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <param name="IsFromApi">Brought by a job search API: it has no board, so <paramref name="Slug"/> is only its name.</param>
public record CompanyDto(
    int Id, string Name, short CompanyTypeId, string CompanyType, bool IsFromApi, string Slug, string? Website, bool IsActive,
    int OpenJobs, DateTimeOffset? LastFetchedAt, string? LastFetchStatus, string? LastError,
    int ConsecutiveFailures, bool IsFailing, DateTimeOffset CreatedAt);

public record CompanyTypeDto(short Id, string Code, string Name);

/// <summary>The whole company, for both add and edit. IsActive is true when left out on add, and unchanged on edit.</summary>
public record CompanyRequest(
    [Required] string Name, [Required] string Slug, [Required] short? CompanyTypeId, string? Website, bool? IsActive);

/// <param name="FromApi">True for companies the job search APIs brought, false for those with a board.</param>
public record CompanyFilter(string? Search, short? TypeId, bool? Active, bool? Failing, bool? FromApi, int? Page, int? PageSize);

public record DeletedCompany(int Id, string Name, int JobsDeleted);

public record SlugCheck(bool Found, int JobCount, string? Error);

/// <summary>Adding, editing, listing and removing the companies the fetch worker reads from. Every change is audited.</summary>
public sealed partial class CompanyAdmin(
    AppDbContext db, AdminAudit audit, IJobSource source, IConfiguration configuration)
{
    private const string Ats = "greenhouse";

    // A Greenhouse board token: letters, digits, hyphen and underscore.
    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,98}$")]
    private static partial Regex SlugPattern();

    /// <summary>From this many failed fetches in a row an active company needs attention. Same setting as the fetch worker.</summary>
    private int FailureThreshold => configuration.GetValue("Fetch:FailureFlagThreshold", 5);

    public async Task<Page<CompanyDto>> ListAsync(CompanyFilter filter, CancellationToken ct)
    {
        var threshold = FailureThreshold;
        var query = db.Companies.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var like = Paging.Like(filter.Search);
            query = query.Where(c => EF.Functions.ILike(c.Name, like, Paging.EscapeChar) || EF.Functions.ILike(c.AtsSlug, like, Paging.EscapeChar));
        }
        if (filter.TypeId is { } typeId) query = query.Where(c => c.CompanyTypeId == typeId);
        if (filter.Active is { } active) query = query.Where(c => c.IsActive == active);
        if (filter.FromApi is { } fromApi) query = query.Where(c => (c.AtsType == Company.FromApi) == fromApi);
        if (filter.Failing == true) query = query.Where(c => c.IsActive && c.ConsecutiveFailures >= threshold);
        if (filter.Failing == false) query = query.Where(c => !(c.IsActive && c.ConsecutiveFailures >= threshold));

        var total = await query.CountAsync(ct);
        var (skip, take) = Paging.Range(filter.Page, filter.PageSize);
        var rows = await query
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Skip(skip).Take(take)
            .ToListAsync(ct);
        return new Page<CompanyDto>(await ToDtosAsync(rows, ct), total);
    }

    public async Task<CompanyDto?> GetAsync(int id, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        return company is null ? null : (await ToDtosAsync([company], ct))[0];
    }

    public Task<List<CompanyTypeDto>> TypesAsync(CancellationToken ct) =>
        db.CompanyTypes.AsNoTracking().OrderBy(t => t.Id).Select(t => new CompanyTypeDto(t.Id, t.Code, t.Name)).ToListAsync(ct);

    public async Task<Outcome<CompanyDto>> CreateAsync(Guid actorId, CompanyRequest request, CancellationToken ct)
    {
        var (fields, problem) = await ValidateAsync(request, null, ct);
        if (problem is not null) return problem;

        var company = new Company
        {
            Name = fields!.Name, AtsType = Ats, AtsSlug = fields.Slug, CompanyTypeId = fields.TypeId,
            Website = fields.Website, IsActive = request.IsActive ?? true, CreatedBy = actorId,
        };
        db.Companies.Add(company);
        // The id is only known after the save, so the audit row is added in a second step of the same transaction.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await TrySaveAsync(ct) is { } conflict) return conflict;
        audit.Record(actorId, "company.create", "company", company.Id, null, Snapshot(company));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Outcome<CompanyDto>.Ok((await GetAsync(company.Id, ct))!);
    }

    public async Task<Outcome<CompanyDto>> UpdateAsync(Guid actorId, int id, CompanyRequest request, CancellationToken ct)
    {
        var company = await db.Companies.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (company is null) return NotFound();
        var (fields, problem) = await ValidateAsync(request, company, ct);
        if (problem is not null) return problem;

        var before = Snapshot(company);
        var wasActive = company.IsActive;
        var detailsBefore = Details.Of(company);
        company.Name = fields!.Name;
        company.AtsSlug = fields.Slug;
        company.CompanyTypeId = fields.TypeId;
        company.Website = fields.Website;
        if (request.IsActive is { } isActive) company.IsActive = isActive;
        company.UpdatedAt = DateTimeOffset.UtcNow;
        var after = Snapshot(company);

        if (company.IsActive != wasActive)
            audit.Record(actorId, company.IsActive ? "company.activate" : "company.deactivate", "company", id, before, after);
        // Name, slug, type or website changed as well. A save that changes nothing at all is still logged once.
        if (company.IsActive == wasActive || detailsBefore != Details.Of(company))
            audit.Record(actorId, "company.update", "company", id, before, after);

        if (await TrySaveAsync(ct) is { } conflict) return conflict;
        return Outcome<CompanyDto>.Ok((await GetAsync(id, ct))!);
    }

    /// <summary>Clears the failure count and the flag after the admin has fixed the cause, for example the slug.</summary>
    public async Task<Outcome<CompanyDto>> ResetFailuresAsync(Guid actorId, int id, CancellationToken ct)
    {
        var company = await db.Companies.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (company is null) return NotFound();
        var before = Snapshot(company);
        company.ConsecutiveFailures = 0;
        company.UpdatedAt = DateTimeOffset.UtcNow;
        audit.Record(actorId, "company.reset-failures", "company", id, before, Snapshot(company));
        await db.SaveChangesAsync(ct);
        return Outcome<CompanyDto>.Ok((await GetAsync(id, ct))!);
    }

    /// <summary>
    /// Removes the company with all its jobs, their role matches, and the users' saved and delivered links to them.
    /// Deactivating is the normal way to stop fetching, so this needs <paramref name="confirm"/>.
    /// </summary>
    public async Task<Outcome<DeletedCompany>> DeleteAsync(Guid actorId, int id, bool confirm, CancellationToken ct)
    {
        var company = await db.Companies.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (company is null) return Outcome<DeletedCompany>.Fail(StatusCodes.Status404NotFound, "That company does not exist.");
        var jobs = await db.Jobs.CountAsync(j => j.CompanyId == id, ct);
        if (!confirm)
            return Outcome<DeletedCompany>.Fail(StatusCodes.Status400BadRequest,
                $"Deleting {company.Name} also deletes its {jobs} stored jobs, and cannot be undone. Set the company to inactive to stop fetching it, or repeat the request with confirm=true.");

        audit.Record(actorId, "company.delete", "company", id, Snapshot(company), new { jobsDeleted = jobs });
        db.Companies.Remove(company); // the database cascades to jobs, job_roles, user_jobs and user_job_deliveries
        await db.SaveChangesAsync(ct);
        return Outcome<DeletedCompany>.Ok(new DeletedCompany(id, company.Name, jobs));
    }

    /// <summary>Asks Greenhouse whether a board exists, so the admin can test a slug before saving it.</summary>
    public async Task<Outcome<SlugCheck>> CheckSlugAsync(string slug, CancellationToken ct)
    {
        slug = slug.Trim().ToLowerInvariant();
        if (!SlugPattern().IsMatch(slug))
            return Outcome<SlugCheck>.Fail(StatusCodes.Status400BadRequest, SlugMessage);
        var result = await source.GetJobsAsync(new Company { Name = slug, AtsType = Ats, AtsSlug = slug }, ct);
        return Outcome<SlugCheck>.Ok(new SlugCheck(result.IsSuccess, result.Jobs.Count, result.Error));
    }

    private const string SlugMessage =
        "The board slug may only use lower case letters, digits, hyphens and underscores, for example \"stripe\".";

    private sealed record Fields(string Name, string Slug, short TypeId, string? Website);

    /// <summary>Cleans the input and checks the rules. Name and slug must be unique, apart from the company being edited.
    /// A company from a job search API has no board, so its slug stays as it is.</summary>
    private async Task<(Fields?, Outcome<CompanyDto>?)> ValidateAsync(CompanyRequest request, Company? own, CancellationToken ct)
    {
        static (Fields?, Outcome<CompanyDto>?) Bad(int status, string title) => (null, Outcome<CompanyDto>.Fail(status, title));

        var name = request.Name.Trim();
        var isFromApi = own?.AtsType == Company.FromApi;
        var slug = isFromApi ? own!.AtsSlug : request.Slug.Trim().ToLowerInvariant();
        var website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim();
        var typeId = request.CompanyTypeId!.Value;

        if (name.Length is 0 or > 200) return Bad(StatusCodes.Status400BadRequest, "The name must have 1 to 200 characters.");
        if (!isFromApi && !SlugPattern().IsMatch(slug)) return Bad(StatusCodes.Status400BadRequest, SlugMessage);
        if (website is not null && (website.Length > 2000 ||
                !Uri.TryCreate(website, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
            return Bad(StatusCodes.Status400BadRequest, "The website must be a web address starting with http:// or https://.");
        if (!await db.CompanyTypes.AnyAsync(t => t.Id == typeId, ct))
            return Bad(StatusCodes.Status400BadRequest, "Choose a valid company type.");

        var ownId = own?.Id;
        var others = db.Companies.Where(c => c.Id != ownId);
        // Names compare without regard to case, so "acme" and "Acme" are not two companies.
        var lowerName = name.ToLower();
        var sameName = await others.Where(c => c.Name.ToLower() == lowerName).Select(c => c.AtsType).FirstOrDefaultAsync(ct);
        if (sameName is not null)
            return Bad(StatusCodes.Status409Conflict, sameName == Company.FromApi
                ? "A job API already brought a company with this name. Delete that one first, then add its board."
                : "A company with this name already exists.");
        if (!isFromApi && await others.AnyAsync(c => c.AtsType == Ats && c.AtsSlug == slug, ct))
            return Bad(StatusCodes.Status409Conflict, "A company with this board slug already exists.");
        return (new Fields(name, slug, typeId, website), null);
    }

    /// <summary>Saves, and turns a lost race on a unique index into the same 409 as the check before it.</summary>
    private async Task<Outcome<CompanyDto>?> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            return Outcome<CompanyDto>.Fail(StatusCodes.Status409Conflict, "A company with this name or board slug already exists.");
        }
    }

    private static Outcome<CompanyDto> NotFound() =>
        Outcome<CompanyDto>.Fail(StatusCodes.Status404NotFound, "That company does not exist.");

    private static object Snapshot(Company c) => new
    {
        c.Name, c.AtsSlug, c.CompanyTypeId, c.Website, c.IsActive, c.ConsecutiveFailures,
    };

    /// <summary>What the edit form changes, apart from the active switch, which has its own audit entry.</summary>
    private sealed record Details(string Name, string Slug, short TypeId, string? Website)
    {
        public static Details Of(Company c) => new(c.Name, c.AtsSlug, c.CompanyTypeId, c.Website);
    }

    /// <summary>Adds the type name and the number of open jobs: two more queries, however long the list.</summary>
    private async Task<List<CompanyDto>> ToDtosAsync(List<Company> companies, CancellationToken ct)
    {
        var ids = companies.Select(c => c.Id).ToList();
        var types = await db.CompanyTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var open = await db.Jobs.AsNoTracking()
            .Where(j => j.IsActive && ids.Contains(j.CompanyId))
            .GroupBy(j => j.CompanyId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var threshold = FailureThreshold;
        return companies.Select(c => new CompanyDto(
            c.Id, c.Name, c.CompanyTypeId, types.GetValueOrDefault(c.CompanyTypeId, ""), c.AtsType == Company.FromApi, c.AtsSlug, c.Website, c.IsActive,
            open.GetValueOrDefault(c.Id), c.LastFetchedAt, c.LastFetchStatus, c.LastError,
            c.ConsecutiveFailures, c.IsActive && c.ConsecutiveFailures >= threshold, c.CreatedAt)).ToList();
    }
}
