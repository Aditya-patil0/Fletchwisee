using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Jobs.Boards;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobAlert.Workers.Fetch;

internal sealed class FoundBoards(AppDbContext db, int failuresToSwitch, ILogger logger)
{
    private readonly Dictionary<string, (string Company, BoardLink Board)> _found = [];

    public static BoardLink? BoardOf(FoundJob job) =>
        job.ApplyLinks.Prepend(job.Job.Url).Select(BoardLink.Parse).FirstOrDefault(b => b is not null);

    public void Collect(IEnumerable<FoundJob> jobs)
    {
        foreach (var job in jobs)
            if (ApiCompanies.HasName(job.Company) && BoardOf(job) is { } board)
                _found.TryAdd(board.Key, (job.Company, board));
    }

    public async Task<int> SaveAsync(CancellationToken ct)
    {
        if (_found.Count == 0) return 0;
        var companies = await db.Companies.AsNoTracking().OrderBy(c => c.AtsType == Company.FromApi).ThenBy(c => c.Id).ToListAsync(ct);
        var known = companies.Where(c => c.AtsType != Company.FromApi).Select(c => BoardLink.Of(c).Key).ToHashSet();
        var byName = new Dictionary<string, Company>();
        foreach (var c in companies)
            foreach (var key in ApiCompanies.KeysOf(c.Name, c.AtsType, c.AtsSlug))
                byName.TryAdd(key, c);

        var saved = 0;
        foreach (var (key, (name, board)) in _found)
        {
            if (known.Contains(key)) continue;
            var nameKey = ApiCompanies.KeyOf(name);
            try
            {
                if (!byName.TryGetValue(nameKey, out var company))
                    byName[nameKey] = await AddAsync(name, board, ct);
                else if (company.AtsType == Company.FromApi || company.ConsecutiveFailures >= failuresToSwitch)
                    await SwitchAsync(company, board, ct);
                else
                    continue;
                known.Add(key);
                saved++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "Fetch: could not save the {Board} board {Slug} of {Company}", board.AtsType, board.Slug, name);
            }
        }
        return saved;
    }

    private async Task<Company> AddAsync(string name, BoardLink board, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var company = new Company
        {
            Name = ApiCompanies.CutName(name), AtsType = board.AtsType, AtsSlug = board.Slug, AtsHost = board.Host, AtsSite = board.Site,
            CompanyTypeId = CompanyType.OtherId, CreatedAt = now, UpdatedAt = now,
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return company;
    }

    private async Task SwitchAsync(Company company, BoardLink board, CancellationToken ct)
    {
        await db.Companies.Where(c => c.Id == company.Id).ExecuteUpdateAsync(set => set
            .SetProperty(c => c.AtsType, board.AtsType)
            .SetProperty(c => c.AtsSlug, board.Slug)
            .SetProperty(c => c.AtsHost, board.Host)
            .SetProperty(c => c.AtsSite, board.Site)
            .SetProperty(c => c.LastFetchedAt, (DateTimeOffset?)null)
            .SetProperty(c => c.LastFetchStatus, (string?)null)
            .SetProperty(c => c.LastError, (string?)null)
            .SetProperty(c => c.ConsecutiveFailures, (short)0)
            .SetProperty(c => c.UpdatedAt, DateTimeOffset.UtcNow), ct);
        company.AtsType = board.AtsType;
        company.ConsecutiveFailures = 0;
    }
}
