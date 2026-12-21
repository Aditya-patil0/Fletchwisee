using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed class SmartRecruitersBoard(BoardHttp http, IBoardJobs known) : IJobBoard
{
    private const string Name = "SmartRecruiters";
    private const int PageSize = 100;
    private const int MaxJobs = 10_000;

    public string Code => JobApi.SmartRecruiters;

    public async Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
    {
        var listed = await BoardDetails.ReadPagesAsync(
            PageSize, MaxJobs, BoardDetails.Parallel, TimeSpan.Zero, (offset, ct) => PageAsync(company, offset, ct), cancellationToken);
        if (!listed.IsSuccess) return JobSourceResult.Fail(listed.Failure!.Value, listed.Error!);
        return await BoardDetails.ReadAsync(known, company, listed.Value!,
            (job, ct) => http.GetAsync(Name, $"{Url(company)}/{Uri.EscapeDataString(job.Id)}", root => ReadDetail(root, job), ct), cancellationToken);
    }

    public async Task<BoardCheck> CheckAsync(Company company, CancellationToken cancellationToken)
    {
        var page = await PageAsync(company, 0, cancellationToken);
        if (!page.IsSuccess) return new BoardCheck(false, 0, page.Error);
        return page.Value!.Total > 0
            ? new BoardCheck(true, page.Value.Total, null)
            : new BoardCheck(false, 0, "no open jobs, or no company with this id");
    }

    private static string Url(Company company) =>
        $"https://api.smartrecruiters.com/v1/companies/{Uri.EscapeDataString(company.AtsSlug)}/postings";

    private Task<BoardAnswer<ListPage>> PageAsync(Company company, int offset, CancellationToken ct) =>
        http.GetAsync(Name, $"{Url(company)}?limit={PageSize}&offset={offset}", root =>
        {
            if (Child(root, "content") is not { ValueKind: JsonValueKind.Array }) throw new JsonException("Missing content");
            var jobs = List(root, "content")
                .Select(p => (Id: Str(p, "id"), Title: BoardText.Title(Str(p, "name"))))
                .Where(p => !string.IsNullOrEmpty(p.Id) && p.Title is not null)
                .Select(p => new ListedJob(p.Id!, p.Title!, p.Id!)).ToList();
            return new ListPage(Child(root, "totalFound") is { ValueKind: JsonValueKind.Number } total ? total.GetInt32() : jobs.Count, jobs);
        }, ct);

    private FetchedJob? ReadDetail(JsonElement root, ListedJob listed)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Missing posting");
        var location = Child(root, "location") ?? default;
        var workplace = IsTrue(location, "hybrid") ? "hybrid" : IsTrue(location, "remote") ? "remote" : null;
        var department = Child(root, "department") is { } d ? Str(d, "label") : null;
        return BoardText.Create(
            listed.Id, listed.Title, BoardText.Places([Str(location, "fullLocation") ?? Str(location, "city")]), department,
            Str(root, "applyUrl") ?? Str(root, "postingUrl"), Description(root), Date(root, "releasedDate"), workplace, Str(location, "country"));
    }

    private static bool IsTrue(JsonElement e, string name) => Child(e, name) is { ValueKind: JsonValueKind.True };

    private string? Description(JsonElement root)
    {
        var max = http.DescriptionMaxChars;
        if (Child(root, "jobAd") is not { } ad || Child(ad, "sections") is not { ValueKind: JsonValueKind.Object } sections) return null;
        var parts = sections.EnumerateObject()
            .Select(s => (Title: Str(s.Value, "title"), Text: HtmlText.ToPlainText(Str(s.Value, "text"), max)))
            .Where(s => s.Text is not null)
            .Select(s => $"{s.Title}\n{s.Text}".Trim());
        return Cut(string.Join("\n\n", parts), max) is { Length: > 0 } text ? text : null;
    }
}
