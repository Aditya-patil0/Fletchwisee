using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed record ListedJob(string Id, string Title, string Path);

internal static class BoardDetails
{
    public const int MaxPerRun = 60;
    public const int Parallel = 6;

    public static async Task<JobSourceResult> ReadAsync(
        IBoardJobs known, Company company, JobList list,
        Func<ListedJob, CancellationToken, Task<BoardAnswer<FetchedJob?>>> readDetail, CancellationToken ct)
    {
        var listed = list.Jobs.DistinctBy(j => j.Id).ToList();
        if (listed.Count == 0) return JobSourceResult.Success([]) with { IsWholeList = list.IsWhole };

        var stored = await known.StoredTitlesAsync(company.Id, ct);
        var changed = listed.Where(j => stored.GetValueOrDefault(j.Id) != j.Title).ToList();
        var wanted = changed.Count == 0 ? [] : await known.TitlesWithRoleAsync(changed.Select(j => j.Title).Distinct().ToArray(), ct);
        var details = await InParallelAsync(changed.Where(j => wanted.Contains(j.Title)).Take(MaxPerRun), Parallel, TimeSpan.Zero, readDetail, ct);

        var jobs = details.Select(d => d.Value).OfType<FetchedJob>().ToList();
        if (jobs.Count == 0 && details.FirstOrDefault(d => !d.IsSuccess && d.Failure != JobSourceFailure.NotFound) is { } failed)
            return JobSourceResult.Fail(failed.Failure!.Value, failed.Error!);

        var read = jobs.Select(j => j.ExternalId).ToHashSet();
        return JobSourceResult.Success(jobs) with
        {
            StillOpen = listed.Select(j => j.Id).Where(id => stored.ContainsKey(id) && !read.Contains(id)).ToList(),
            IsWholeList = list.IsWhole,
        };
    }

    public static async Task<BoardAnswer<JobList>> ReadPagesAsync(
        int pageSize, int maxJobs, int parallel, TimeSpan pause, Func<int, CancellationToken, Task<BoardAnswer<ListPage>>> readPage, CancellationToken ct)
    {
        var first = await readPage(0, ct);
        if (!first.IsSuccess) return BoardAnswer<JobList>.Fail(first.Failure!.Value, first.Error!);

        var offsets = new List<int>();
        for (var offset = pageSize; offset < Math.Min(first.Value!.Total, maxJobs); offset += pageSize) offsets.Add(offset);
        var pages = await InParallelAsync(offsets, parallel, pause, readPage, ct);
        if (pages.FirstOrDefault(p => !p.IsSuccess && p.Failure != JobSourceFailure.RateLimited) is { } failed)
            return BoardAnswer<JobList>.Fail(failed.Failure!.Value, failed.Error!);
        return new BoardAnswer<JobList>(new JobList(
            [.. first.Value.Jobs, .. pages.Where(p => p.IsSuccess).SelectMany(p => p.Value!.Jobs)], pages.All(p => p.IsSuccess)));
    }

    private static async Task<List<BoardAnswer<TOut>>> InParallelAsync<TIn, TOut>(
        IEnumerable<TIn> items, int parallel, TimeSpan pause, Func<TIn, CancellationToken, Task<BoardAnswer<TOut>>> run, CancellationToken ct)
    {
        using var limit = new SemaphoreSlim(parallel);
        var isRefused = false;
        var answers = await Task.WhenAll(items.Select(async item =>
        {
            await limit.WaitAsync(ct);
            try
            {
                if (Volatile.Read(ref isRefused)) return null;
                if (pause > TimeSpan.Zero) await Task.Delay(pause, ct);
                var answer = await run(item, ct);
                if (answer.Failure == JobSourceFailure.RateLimited) Volatile.Write(ref isRefused, true);
                return answer;
            }
            finally
            {
                limit.Release();
            }
        }).ToList());
        return answers.OfType<BoardAnswer<TOut>>().ToList();
    }
}

internal sealed record ListPage(int Total, List<ListedJob> Jobs);

internal sealed record JobList(List<ListedJob> Jobs, bool IsWhole);
