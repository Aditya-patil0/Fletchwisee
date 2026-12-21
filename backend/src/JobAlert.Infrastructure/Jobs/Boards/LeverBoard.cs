using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed class LeverBoard(BoardHttp http) : IJobBoard
{
    public string Code => JobApi.Lever;

    public async Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
    {
        var url = $"https://api.lever.co/v0/postings/{Uri.EscapeDataString(company.AtsSlug)}?mode=json";
        var answer = await http.GetAsync("Lever", url, Read, cancellationToken);
        return answer.IsSuccess ? JobSourceResult.Success(answer.Value!) : JobSourceResult.Fail(answer.Failure!.Value, answer.Error!);
    }

    private List<FetchedJob> Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array) throw new JsonException("Missing postings");
        var jobs = new List<FetchedJob>();
        foreach (var p in root.EnumerateArray())
        {
            var categories = Child(p, "categories") ?? default;
            var places = List(categories, "allLocations")
                .Select(l => l.ValueKind == JsonValueKind.String ? l.GetString() : null)
                .Prepend(Str(categories, "location"));
            var job = BoardText.Create(
                Str(p, "id"), Str(p, "text"), BoardText.Places(places), Str(categories, "department") ?? Str(categories, "team"),
                Str(p, "applyUrl") ?? Str(p, "hostedUrl"), Description(p), PostedAt(p), Str(p, "workplaceType"), Str(p, "country"));
            if (job is not null) jobs.Add(job);
        }
        return jobs;
    }

    private string? Description(JsonElement posting)
    {
        var max = http.DescriptionMaxChars;
        var parts = List(posting, "lists")
            .Select(l => $"{Str(l, "text")}\n{HtmlText.ToPlainText(Str(l, "content"), max)}")
            .Prepend(Str(posting, "descriptionPlain"))
            .Append(Str(posting, "additionalPlain"))
            .Select(part => part?.Trim())
            .Where(part => !string.IsNullOrEmpty(part));
        return Cut(string.Join("\n\n", parts), max) is { Length: > 0 } text ? text : null;
    }

    private static DateTimeOffset? PostedAt(JsonElement posting) =>
        Child(posting, "createdAt") is { ValueKind: JsonValueKind.Number } created && created.TryGetInt64(out var ms)
            && ms > 0 && ms < DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : null;
}
