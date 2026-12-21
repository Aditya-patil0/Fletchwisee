using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed class AshbyBoard(BoardHttp http) : IJobBoard
{
    public string Code => JobApi.Ashby;

    public async Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
    {
        var url = $"https://api.ashbyhq.com/posting-api/job-board/{Uri.EscapeDataString(company.AtsSlug)}?includeCompensation=true";
        var answer = await http.GetAsync("Ashby", url, Read, cancellationToken);
        return answer.IsSuccess ? JobSourceResult.Success(answer.Value!) : JobSourceResult.Fail(answer.Failure!.Value, answer.Error!);
    }

    private List<FetchedJob> Read(JsonElement root)
    {
        if (Child(root, "jobs") is not { ValueKind: JsonValueKind.Array }) throw new JsonException("Missing jobs");
        var jobs = new List<FetchedJob>();
        foreach (var j in List(root, "jobs"))
        {
            if (Child(j, "isListed") is { ValueKind: JsonValueKind.False }) continue;
            var places = List(j, "secondaryLocations").Select(l => Str(l, "location")).Prepend(Str(j, "location"));
            var workplace = Str(j, "workplaceType") ?? (Child(j, "isRemote") is { ValueKind: JsonValueKind.True } ? "remote" : null);
            var job = BoardText.Create(
                Str(j, "id"), Str(j, "title"), BoardText.Places(places), Str(j, "department"),
                Str(j, "applyUrl") ?? Str(j, "jobUrl"), Cut(Str(j, "descriptionPlain")?.Trim(), http.DescriptionMaxChars),
                Date(j, "publishedAt"), workplace, null);
            if (job is not null) jobs.Add(job);
        }
        return jobs;
    }
}
