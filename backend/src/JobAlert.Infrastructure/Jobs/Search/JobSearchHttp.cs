using System.Net;
using System.Text;
using System.Text.Json;
using JobAlert.Core.Jobs;
using Microsoft.Extensions.Options;
using static JobAlert.Infrastructure.Jobs.JobText;

namespace JobAlert.Infrastructure.Jobs.Search;

/// <summary>
/// One request to a job search API, with retries. The keys are part of the address or a header, so nothing here logs a
/// request, and every key is taken out of an error text. Problems come back as a failure; only cancellation throws.
/// </summary>
public sealed class JobSearchHttp(HttpClient http, IOptions<JobApiOptions> options)
{
    private const int MaxErrorLength = 200;
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(30);

    /// <param name="name">The name of the API for error texts.</param>
    /// <param name="read">Turns the answer into jobs. A JsonException means that the answer has another form than expected.</param>
    public Task<JobSearchResult> GetAsync(
        string name, string url, IReadOnlyList<(string Name, string Value)> headers, JobApiKeys keys, int maxCalls,
        Func<JsonElement, JobSearchResult> read, CancellationToken ct) =>
        SendAsync(name, HttpMethod.Get, url, null, headers, keys, maxCalls, read, ct);

    public Task<JobSearchResult> PostAsync(
        string name, string url, object body, IReadOnlyList<(string Name, string Value)> headers, JobApiKeys keys, int maxCalls,
        Func<JsonElement, JobSearchResult> read, CancellationToken ct) =>
        SendAsync(name, HttpMethod.Post, url, JsonSerializer.Serialize(body), headers, keys, maxCalls, read, ct);

    private async Task<JobSearchResult> SendAsync(
        string name, HttpMethod method, string url, string? json, IReadOnlyList<(string Name, string Value)> headers, JobApiKeys keys,
        int maxCalls, Func<JsonElement, JobSearchResult> read, CancellationToken ct)
    {
        var o = options.Value;
        for (var attempt = 0; ; attempt++)
        {
            var (result, retryAfter) = await TryOnceAsync(name, method, url, json, headers, read, o.TimeoutSec, ct);
            result = result with { Calls = attempt + 1 };
            if (result.IsSuccess) return result;
            if (attempt >= o.Retries || result.Calls >= maxCalls || !IsRetryable(result.Failure!.Value))
                return result with { Error = Cut(Redact(result.Error ?? "", keys), MaxErrorLength) };

            var wait = retryAfter ?? TimeSpan.FromMilliseconds(o.BackoffBaseMs * Math.Pow(2, attempt));
            await Task.Delay(wait < TimeSpan.Zero ? TimeSpan.Zero : wait > MaxRetryAfter ? MaxRetryAfter : wait, ct);
        }
    }

    private static bool IsRetryable(JobSourceFailure f) =>
        f is JobSourceFailure.RateLimited or JobSourceFailure.ServerError or JobSourceFailure.Timeout or JobSourceFailure.Network;

    private async Task<(JobSearchResult Result, TimeSpan? RetryAfter)> TryOnceAsync(
        string name, HttpMethod method, string url, string? json, IReadOnlyList<(string Name, string Value)> headers,
        Func<JsonElement, JobSearchResult> read, int timeoutSec, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            request.Headers.UserAgent.ParseAdd("Fletchwisee-JobFetcher/1.0");
            request.Headers.Accept.ParseAdd("application/json");
            foreach (var (header, value) in headers) request.Headers.TryAddWithoutValidation(header, value);

            using var response = await http.SendAsync(request, timeout.Token);
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                var failure = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => JobSourceFailure.KeyRefused,
                    HttpStatusCode.TooManyRequests => JobSourceFailure.RateLimited,
                    _ when status >= 500 => JobSourceFailure.ServerError,
                    _ => JobSourceFailure.BadResponse,
                };
                var meaning = failure switch
                {
                    JobSourceFailure.KeyRefused => " (check the key)",
                    JobSourceFailure.RateLimited => " (the limit of the account is reached)",
                    _ => "",
                };
                var reason = ReasonIn(await response.Content.ReadAsStringAsync(timeout.Token));
                var after = response.Headers.RetryAfter;
                return (JobSearchResult.Fail(failure, $"{name} answered {status}{meaning}{(reason is null ? "" : ": " + reason)}"),
                    after?.Delta ?? (after?.Date - DateTimeOffset.UtcNow));
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            return (read(doc.RootElement), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return (JobSearchResult.Fail(JobSourceFailure.Timeout, $"{name} did not answer within {timeoutSec} s"), null);
        }
        catch (HttpRequestException ex)
        {
            return (JobSearchResult.Fail(JobSourceFailure.Network, $"{name} could not be reached: {ex.Message}"), null);
        }
        catch (JsonException)
        {
            return (JobSearchResult.Fail(JobSourceFailure.BadResponse, $"The answer of {name} was not in the expected form"), null);
        }
    }

    /// <summary>What the provider says about an error, for example "You are not subscribed to this API."</summary>
    private static string? ReasonIn(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            foreach (var name in new[] { "message", "error", "display", "doc" })
                if (Clean(Str(doc.RootElement, name)) is { Length: > 0 } text)
                    return text;
        }
        catch (JsonException)
        {
            return string.IsNullOrWhiteSpace(body) || body.Contains('<') ? null : Clean(body)!.Trim();
        }
        return null;
    }

    private static string Redact(string text, JobApiKeys keys)
    {
        foreach (var secret in new[] { keys.ApiKey, keys.AppId })
            if (!string.IsNullOrEmpty(secret))
                text = text.Replace(secret, "•••").Replace(Uri.EscapeDataString(secret), "•••");
        return text;
    }
}
