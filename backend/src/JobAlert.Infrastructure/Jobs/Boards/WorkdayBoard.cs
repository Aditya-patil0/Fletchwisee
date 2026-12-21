using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed class WorkdayBoard(BoardHttp http, IBoardJobs known) : IJobBoard
{
    private const string Name = "Workday";
    private const int PageSize = 20;
    private const int MaxJobs = 2000;
    private const int MaxId = 64;
    private static readonly TimeSpan PagePause = TimeSpan.FromMilliseconds(250);

    public string Code => JobApi.Workday;

    public async Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
    {
        if (Url(company) is not { } url) return JobSourceResult.Fail(JobSourceFailure.NotFound, "The Workday host or site is missing");
        var listed = await BoardDetails.ReadPagesAsync(
            PageSize, MaxJobs, parallel: 1, PagePause, (offset, ct) => PageAsync(url, offset, ct), cancellationToken);
        if (!listed.IsSuccess) return JobSourceResult.Fail(listed.Failure!.Value, listed.Error!);
        return await BoardDetails.ReadAsync(known, company, listed.Value!,
            (job, ct) => http.GetAsync(Name, url + job.Path, root => ReadDetail(root, job, company), ct), cancellationToken);
    }

    public async Task<BoardCheck> CheckAsync(Company company, CancellationToken cancellationToken)
    {
        if (Url(company) is not { } url) return new BoardCheck(false, 0, "The Workday host or site is missing");
        var page = await PageAsync(url, 0, cancellationToken);
        return new BoardCheck(page.IsSuccess, page.Value?.Total ?? 0, page.Error);
    }

    private static string? Url(Company c) =>
        BoardLink.IsWorkdayHost(c.AtsHost) && !string.IsNullOrEmpty(c.AtsSite)
            ? $"https://{c.AtsHost}/wday/cxs/{Uri.EscapeDataString(c.AtsSlug)}/{Uri.EscapeDataString(c.AtsSite)}"
            : null;

    private Task<BoardAnswer<ListPage>> PageAsync(string url, int offset, CancellationToken ct) =>
        http.PostAsync(Name, $"{url}/jobs", new { appliedFacets = new { }, limit = PageSize, offset, searchText = "" }, root =>
        {
            if (Child(root, "jobPostings") is not { ValueKind: JsonValueKind.Array }) throw new JsonException("Missing jobPostings");
            var jobs = List(root, "jobPostings")
                .Select(p => (Path: Str(p, "externalPath"), Title: BoardText.Title(Str(p, "title"))))
                .Where(p => p.Path is ['/', ..] && p.Title is not null)
                .Select(p => new ListedJob(IdOf(p.Path!), p.Title!, p.Path!)).ToList();
            return new ListPage(Child(root, "total") is { ValueKind: JsonValueKind.Number } total ? total.GetInt32() : jobs.Count, jobs);
        }, ct);

    private static string IdOf(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var id = name[(name.LastIndexOf('_') + 1)..];
        if (id.Length == 0) id = name;
        return id.Length <= MaxId ? id : id[^MaxId..];
    }

    private FetchedJob? ReadDetail(JsonElement root, ListedJob listed, Company company)
    {
        if (Child(root, "jobPostingInfo") is not { ValueKind: JsonValueKind.Object } info) throw new JsonException("Missing jobPostingInfo");
        var places = List(info, "additionalLocations")
            .Select(l => l.ValueKind == JsonValueKind.String ? l.GetString() : null)
            .Prepend(Str(info, "location"));
        var country = Child(info, "jobRequisitionLocation") is { } place && Child(place, "country") is { } c ? Str(c, "alpha2Code") : null;
        return BoardText.Create(
            listed.Id, listed.Title, BoardText.Places(places), null,
            Str(info, "externalUrl") ?? $"https://{company.AtsHost}/{company.AtsSite}{listed.Path}",
            HtmlText.ToPlainText(Str(info, "jobDescription"), http.DescriptionMaxChars), Date(info, "startDate"), Str(info, "remoteType"), country);
    }
}
