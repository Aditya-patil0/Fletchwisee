namespace JobAlert.Infrastructure.Jobs.Boards;

public interface IBoardJobs
{
    Task<HashSet<string>> TitlesWithRoleAsync(string[] titles, CancellationToken cancellationToken);

    Task<Dictionary<string, string>> StoredTitlesAsync(int companyId, CancellationToken cancellationToken);
}
