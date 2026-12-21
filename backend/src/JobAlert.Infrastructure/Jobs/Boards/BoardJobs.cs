using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed class BoardJobs(IServiceScopeFactory scopes) : IBoardJobs
{
    public async Task<HashSet<string>> TitlesWithRoleAsync(string[] titles, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await JobRoleMatcher.TitlesWithRoleAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), titles, cancellationToken);
    }

    public async Task<Dictionary<string, string>> StoredTitlesAsync(int companyId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Jobs.AsNoTracking()
            .Where(j => j.CompanyId == companyId && JobApi.Boards.Contains(j.Source))
            .ToDictionaryAsync(j => j.ExternalId, j => j.Title, cancellationToken);
    }
}
