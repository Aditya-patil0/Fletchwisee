using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed class JobBoards(IEnumerable<IJobBoard> boards) : IJobSource
{
    public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken) =>
        Find(company)?.GetJobsAsync(company, cancellationToken)
        ?? Task.FromResult(JobSourceResult.Fail(JobSourceFailure.NotFound, $"Unknown board type {company.AtsType}"));

    public Task<BoardCheck> CheckAsync(Company company, CancellationToken cancellationToken) =>
        Find(company)?.CheckAsync(company, cancellationToken)
        ?? Task.FromResult(new BoardCheck(false, 0, $"Unknown board type {company.AtsType}"));

    private IJobBoard? Find(Company company) => boards.FirstOrDefault(b => b.Code == company.AtsType);
}
