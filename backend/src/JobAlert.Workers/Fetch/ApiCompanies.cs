using System.Security.Cryptography;
using System.Text;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Jobs.Search;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Workers.Fetch;

/// <summary>
/// Finds the company of a job that a job search API returned, and adds the ones we do not know yet. A company that an
/// admin switched off stays off, and one whose Greenhouse board is read keeps only the jobs of that board.
/// </summary>
internal sealed class ApiCompanies(AppDbContext db, bool boardsAreRead)
{
    /// <summary>For jobs that come without a company name.</summary>
    private const string NoName = "Company not given";

    private const int MaxName = 200;
    private const int MaxSlug = 100;

    private sealed record Known(int Id, bool Skip);

    private Dictionary<string, Known>? _byKey;

    /// <summary>The id for each of these names. Names whose jobs must not be stored are left out.</summary>
    public async Task<Dictionary<string, int>> ResolveAsync(IEnumerable<string> names, CancellationToken ct)
    {
        var keys = names.Distinct().ToDictionary(n => n, KeyOf);
        try
        {
            await AddMissingAsync(keys, ct);
        }
        catch (DbUpdateException)
        {
            // Someone added one of them at the same moment. Read the list again and add the rest.
            db.ChangeTracker.Clear();
            _byKey = null;
            await AddMissingAsync(keys, ct);
        }
        return keys.Where(k => !_byKey![k.Value].Skip).ToDictionary(k => k.Key, k => _byKey![k.Value].Id);
    }

    private async Task AddMissingAsync(Dictionary<string, string> keys, CancellationToken ct)
    {
        _byKey ??= await LoadAsync(ct);
        var added = new Dictionary<string, Company>();
        foreach (var (name, key) in keys)
        {
            if (_byKey.ContainsKey(key) || added.ContainsKey(key)) continue;
            var now = DateTimeOffset.UtcNow;
            added[key] = new Company
            {
                Name = key == KeyOf(NoName) ? NoName : Cut(name, MaxName),
                AtsType = Company.FromApi,
                AtsSlug = key.Replace(' ', '-'),
                CompanyTypeId = CompanyType.OtherId,
                CreatedAt = now,
                UpdatedAt = now,
            };
        }
        if (added.Count == 0) return;
        db.Companies.AddRange(added.Values);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        foreach (var (key, company) in added) _byKey[key] = new Known(company.Id, false);
    }

    private async Task<Dictionary<string, Known>> LoadAsync(CancellationToken ct)
    {
        var companies = await db.Companies.AsNoTracking()
            .OrderBy(c => c.AtsType == Company.FromApi).ThenBy(c => c.Id) // a board comes before an API company
            .Select(c => new { c.Id, c.Name, c.AtsType, c.AtsSlug, c.IsActive }).ToListAsync(ct);
        var byKey = new Dictionary<string, Known>();
        foreach (var c in companies)
        {
            var isBoard = c.AtsType != Company.FromApi;
            var known = new Known(c.Id, !c.IsActive || (isBoard && boardsAreRead));
            byKey.TryAdd(KeyOf(c.Name), known);
            // The slug of an API company is made from the name it had first, so it is still found after an admin renamed it.
            if (!isBoard) byKey.TryAdd(c.AtsSlug.Replace('-', ' '), known);
        }
        return byKey;
    }

    private static string KeyOf(string name)
    {
        var key = FoundJobs.CompanyKey(Cut(name, MaxName));
        if (key.Length == 0) key = FoundJobs.CompanyKey(NoName);
        if (key.Length <= MaxSlug) return key;
        // Too long for a slug: the start, and a mark that keeps two long names apart.
        var mark = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..8].ToLowerInvariant();
        return $"{key[..(MaxSlug - 9)].TrimEnd()} {mark}";
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd();
}
