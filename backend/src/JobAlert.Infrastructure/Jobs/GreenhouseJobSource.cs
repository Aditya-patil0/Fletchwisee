using System.Globalization;
using System.Net;
using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Reads a company's open jobs from the public Greenhouse Job Board API:
/// GET {BaseUrl}/{slug}/jobs?content=true. One request per company, no key. The response has the
/// description of every job, so it can be large (a few MB for a big board); it is read as a stream.
/// </summary>
/// <remarks>
/// Retries 429, 5xx, timeouts and connection errors up to <see cref="GreenhouseOptions.Retries"/> times with
/// exponential backoff (and Retry-After on 429). A 404 (wrong slug) or other 4xx is not retried.
/// Provider problems come back as a failed <see cref="JobSourceResult"/>; only cancellation throws.
/// </remarks>
public sealed class GreenhouseJobSource : IJobSource
{
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly GreenhouseOptions _options;
    private readonly ILogger<GreenhouseJobSource> _logger;

    public GreenhouseJobSource(HttpClient http, IOptions<GreenhouseOptions> options, ILogger<GreenhouseJobSource> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
    {
        var url = $"{_options.BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(company.AtsSlug)}/jobs?content=true";
        JobSourceResult last = JobSourceResult.Fail(JobSourceFailure.Network, "No request was made");

        TimeSpan? retryAfter = null;

        for (var attempt = 0; attempt <= _options.Retries; attempt++)
        {
            if (attempt > 0)
            {
                var delay = RetryDelay(attempt, last, retryAfter);
                _logger.LogDebug("Greenhouse {Slug}: retry {Attempt} in {Ms} ms ({Error})",
                    company.AtsSlug, attempt, delay.TotalMilliseconds, last.Error);
                await Task.Delay(delay, cancellationToken);
            }

            (last, retryAfter) = await TryOnceAsync(url, cancellationToken);
            if (last.IsSuccess || !IsRetryable(last.Failure!.Value)) return last;
        }

        return last;
    }

    private static bool IsRetryable(JobSourceFailure f) =>
        f is JobSourceFailure.RateLimited or JobSourceFailure.ServerError or JobSourceFailure.Timeout or JobSourceFailure.Network;

    private TimeSpan RetryDelay(int attempt, JobSourceResult previous, TimeSpan? serverAsked)
    {
        if (previous.Failure == JobSourceFailure.RateLimited && serverAsked is { } asked)
            return asked < TimeSpan.Zero ? TimeSpan.Zero : asked > MaxRetryAfter ? MaxRetryAfter : asked;

        var backoff = _options.BackoffBaseMs * Math.Pow(2, attempt - 1);
        var jitter = backoff * 0.2 * Random.Shared.NextDouble();
        return TimeSpan.FromMilliseconds(backoff + jitter);
    }

    private async Task<(JobSourceResult Result, TimeSpan? RetryAfter)> TryOnceAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSec));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd(_options.UserAgent);
            request.Headers.Accept.ParseAdd("application/json");

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return (JobSourceResult.Fail(JobSourceFailure.NotFound, "Board not found (check the Greenhouse slug)"), null);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return (JobSourceResult.Fail(JobSourceFailure.RateLimited, "Greenhouse answered 429 (rate limited)"), ReadRetryAfter(response));
            if ((int)response.StatusCode >= 500)
                return (JobSourceResult.Fail(JobSourceFailure.ServerError, $"Greenhouse answered {(int)response.StatusCode}"), null);
            if (!response.IsSuccessStatusCode)
                return (JobSourceResult.Fail(JobSourceFailure.BadResponse, $"Greenhouse answered {(int)response.StatusCode}"), null);

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            return (JobSourceResult.Success(Parse(doc.RootElement)), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return (JobSourceResult.Fail(JobSourceFailure.Timeout, $"No answer within {_options.TimeoutSec} s"), null);
        }
        catch (HttpRequestException ex)
        {
            return (JobSourceResult.Fail(JobSourceFailure.Network, $"Connection problem: {ex.Message}"), null);
        }
        catch (JsonException)
        {
            return (JobSourceResult.Fail(JobSourceFailure.BadResponse, "Greenhouse answer was not valid JSON"), null);
        }
    }

    private static TimeSpan? ReadRetryAfter(HttpResponseMessage response)
    {
        var h = response.Headers.RetryAfter;
        if (h?.Delta is { } delta) return delta;
        if (h?.Date is { } date) return date - DateTimeOffset.UtcNow;
        return null;
    }

    private IReadOnlyList<FetchedJob> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("jobs", out var jobs)
            || jobs.ValueKind != JsonValueKind.Array)
            throw new JsonException("Missing jobs array");

        var result = new List<FetchedJob>(jobs.GetArrayLength());
        foreach (var j in jobs.EnumerateArray())
        {
            var id = j.TryGetProperty("id", out var idEl) ? Clean(idEl.ToString()) : null;
            var title = Clean(Str(j, "title"))?.Trim();
            var url = Str(j, "absolute_url");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title) || !IsHttpUrl(url)) continue;

            string? location = null;
            if (j.TryGetProperty("location", out var loc) && loc.ValueKind == JsonValueKind.Object)
                location = Clean(Str(loc, "name"))?.Trim();

            string? department = null;
            if (j.TryGetProperty("departments", out var deps) && deps.ValueKind == JsonValueKind.Array && deps.GetArrayLength() > 0)
                department = Clean(Str(deps[0], "name"))?.Trim();

            result.Add(new FetchedJob(
                ExternalId: Cut(id, 64)!,
                Title: Cut(title, 500)!,
                Location: Cut(location, 300),
                Department: Cut(department, 200),
                Url: url!,
                DescriptionText: Clean(HtmlText.ToPlainText(Str(j, "content"), _options.DescriptionMaxChars)),
                PostedAt: Date(j, "first_published") ?? Date(j, "updated_at"),
                WorkMode: WorkModeClassifier.Classify(location, title)));
        }

        return result;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static DateTimeOffset? Date(JsonElement e, string name) =>
        DateTimeOffset.TryParse(Str(e, name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static bool IsHttpUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    /// <summary>PostgreSQL text cannot hold a NUL character, and one in a batch would fail the whole batch.</summary>
    private static string? Clean(string? s) => s is null || !s.Contains('\0') ? s : s.Replace("\0", string.Empty);

    private static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
