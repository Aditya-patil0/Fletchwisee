using System.ComponentModel.DataAnnotations;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs.Boards;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <param name="IsFromApi">Brought by a job search API: it has no board, so <paramref name="Slug"/> is only its name.</param>
public record CompanyDto(
    int Id, string Name, short CompanyTypeId, string CompanyType, bool IsFromApi, string AtsType, string Slug, string? Host, string? Site,
    string? Website, bool IsActive,
    int OpenJobs, DateTimeOffset? LastFetchedAt, string? LastFetchStatus, string? LastError,
    int ConsecutiveFailures, bool IsFailing, DateTimeOffset CreatedAt);

public record CompanyTypeDto(short Id, string Code, string Name);

/// <summary>The whole company, for both add and edit. IsActive is true when left out on add, and unchanged on edit.</summary>
public record CompanyRequest(
    [Required] string Name, [Required] string Slug, [Required] short? CompanyTypeId, string? Website, bool? IsActive,
    string? AtsType, string? Host, string? Site);

/// <param name="FromApi">True for companies the job search APIs brought, false for those with a board.</param>
public record CompanyFilter(string? Search, short? TypeId, bool? Active, bool? Failing, bool? FromApi, int? Page, int? PageSize);

public record DeletedCompany(int Id, string Name, int JobsDeleted);

public record SlugCheck(bool Found, int JobCount, string? Error);

/// <summary>Adding, editing, listing and removing the companies the fetch worker reads from. Every change is audited.</summary>
public sealed class CompanyAdmin(
    AppDbContext db, AdminAudit audit, IJobSource source, IConfiguration configuration)
{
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
            Name = fields!.Name, AtsType = fields.Board.AtsType, AtsSlug = fields.Board.Slug, AtsHost = fields.Board.Host,
            AtsSite = fields.Board.Site, CompanyTypeId = fields.TypeId,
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
        if (company.AtsType != fields.Board.AtsType)
        {
            company.LastFetchedAt = null;
            company.LastFetchStatus = null;
            company.LastError = null;
            company.ConsecutiveFailures = 0;
        }
        company.AtsType = fields.Board.AtsType;
        company.AtsSlug = fields.Board.Slug;
        company.AtsHost = fields.Board.Host;
        company.AtsSite = fields.Board.Site;
        company.CompanyTypeId = fields.TypeId;
        company.Website = fields.Website;
        if (request.IsActive is { } isActive) company.IsActive = isActive;
        company.UpdatedAt = DateTimeOffset.UtcNow;
        var after = Snapshot(company);

        if (company.IsActive != wasActive)
            audit.Record(actorId, company.IsActive ? "company.activate" : "company.deactivate", "company", id, before, after);
        // Name, board, type or website changed as well. A save that changes nothing at all is still logged once.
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

    /// <summary>Asks the job board service whether a board exists, so the admin can test it before saving it.</summary>
    public async Task<Outcome<SlugCheck>> CheckSlugAsync(string? atsType, string slug, string? host, string? site, CancellationToken ct)
    {
        var board = BoardLink.Tidy(atsType ?? JobApi.Greenhouse, slug, host, site);
        if (board.Problem() is { } problem) return Outcome<SlugCheck>.Fail(StatusCodes.Status400BadRequest, problem);
        var check = await source.CheckAsync(
            new Company { Name = board.Slug, AtsType = board.AtsType, AtsSlug = board.Slug, AtsHost = board.Host, AtsSite = board.Site }, ct);
        return Outcome<SlugCheck>.Ok(new SlugCheck(check.Found, check.JobCount, check.Error));
    }

    private sealed record Fields(string Name, BoardLink Board, short TypeId, string? Website);

    /// <summary>Cleans the input and checks the rules. Name and board must be unique, apart from the company being edited.
    /// A company from a job search API has no board, so its slug stays as it is until an admin chooses a board type.</summary>
    private async Task<(Fields?, Outcome<CompanyDto>?)> ValidateAsync(CompanyRequest request, Company? own, CancellationToken ct)
    {
        static (Fields?, Outcome<CompanyDto>?) Bad(int status, string title) => (null, Outcome<CompanyDto>.Fail(status, title));

        var name = request.Name.Trim();
        var isFromApi = own?.AtsType == Company.FromApi && request.AtsType is null or Company.FromApi;
        var board = isFromApi ? BoardLink.Of(own!)
            : BoardLink.Tidy(request.AtsType ?? own?.AtsType ?? JobApi.Greenhouse, request.Slug, request.Host ?? own?.AtsHost, request.Site ?? own?.AtsSite);
        var website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim();
        var typeId = request.CompanyTypeId!.Value;

        if (name.Length is 0 or > 200) return Bad(StatusCodes.Status400BadRequest, "The name must have 1 to 200 characters.");
        if (!isFromApi && board.Problem() is { } boardProblem) return Bad(StatusCodes.Status400BadRequest, boardProblem);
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
                ? "A job API already brought a company with this name. Edit that one and choose its board type."
                : "A company with this name already exists.");
        var lowerSlug = board.Slug.ToLowerInvariant();
        var lowerSite = board.Site?.ToLowerInvariant();
        if (!isFromApi && await others.AnyAsync(c => c.AtsType == board.AtsType && c.AtsSlug.ToLower() == lowerSlug
                && (lowerSite == null || c.AtsSite!.ToLower() == lowerSite), ct))
            return Bad(StatusCodes.Status409Conflict, "A company with this board already exists.");
        return (new Fields(name, board, typeId, website), null);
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
            return Outcome<CompanyDto>.Fail(StatusCodes.Status409Conflict, "A company with this name or board already exists.");
        }
    }

    private static Outcome<CompanyDto> NotFound() =>
        Outcome<CompanyDto>.Fail(StatusCodes.Status404NotFound, "That company does not exist.");

    private static object Snapshot(Company c) => new
    {
        c.Name, c.AtsType, c.AtsSlug, c.AtsHost, c.AtsSite, c.CompanyTypeId, c.Website, c.IsActive, c.ConsecutiveFailures,
    };

    /// <summary>What the edit form changes, apart from the active switch, which has its own audit entry.</summary>
    private sealed record Details(string Name, BoardLink Board, short TypeId, string? Website)
    {
        public static Details Of(Company c) => new(c.Name, BoardLink.Of(c), c.CompanyTypeId, c.Website);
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
            c.Id, c.Name, c.CompanyTypeId, types.GetValueOrDefault(c.CompanyTypeId, ""), c.AtsType == Company.FromApi,
            c.AtsType, c.AtsSlug, c.AtsHost, c.AtsSite, c.Website, c.IsActive,
            open.GetValueOrDefault(c.Id), c.LastFetchedAt, c.LastFetchStatus, c.LastError,
            c.ConsecutiveFailures, c.IsActive && c.ConsecutiveFailures >= threshold, c.CreatedAt)).ToList();
    }
}
