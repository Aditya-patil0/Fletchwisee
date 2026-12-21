using System.Net;
using System.Text;
using System.Text.Json;
using JobAlert.Core.Jobs;
using Microsoft.Extensions.Options;

namespace JobAlert.Infrastructure.Jobs.Boards;

public sealed record BoardAnswer<T>(T? Value, JobSourceFailure? Failure = null, string? Error = null)
{
    public bool IsSuccess => Failure is null;

    public static BoardAnswer<T> Fail(JobSourceFailure failure, string error) => new(default, failure, error);
}

public sealed class BoardHttp(HttpClient http, IOptions<GreenhouseOptions> options)
{
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(30);

    public int DescriptionMaxChars => options.Value.DescriptionMaxChars;

    public Task<BoardAnswer<T>> GetAsync<T>(string board, string url, Func<JsonElement, T> read, CancellationToken ct) =>
        SendAsync(board, HttpMethod.Get, url, null, read, ct);

    public Task<BoardAnswer<T>> PostAsync<T>(string board, string url, object body, Func<JsonElement, T> read, CancellationToken ct) =>
        SendAsync(board, HttpMethod.Post, url, JsonSerializer.Serialize(body), read, ct);

    private async Task<BoardAnswer<T>> SendAsync<T>(
        string board, HttpMethod method, string url, string? json, Func<JsonElement, T> read, CancellationToken ct)
    {
        var o = options.Value;
        for (var attempt = 0; ; attempt++)
        {
            var (answer, retryAfter) = await TryOnceAsync(board, method, url, json, read, ct);
            if (answer.IsSuccess || attempt >= o.Retries || !IsRetryable(answer.Failure!.Value)) return answer;

            var backoff = o.BackoffBaseMs * Math.Pow(2, attempt);
            var wait = retryAfter ?? TimeSpan.FromMilliseconds(backoff + backoff * 0.2 * Random.Shared.NextDouble());
            await Task.Delay(wait < TimeSpan.Zero ? TimeSpan.Zero : wait > MaxRetryAfter ? MaxRetryAfter : wait, ct);
        }
    }

    private static bool IsRetryable(JobSourceFailure f) =>
        f is JobSourceFailure.RateLimited or JobSourceFailure.ServerError or JobSourceFailure.Timeout or JobSourceFailure.Network;

    private async Task<(BoardAnswer<T> Answer, TimeSpan? RetryAfter)> TryOnceAsync<T>(
        string board, HttpMethod method, string url, string? json, Func<JsonElement, T> read, CancellationToken ct)
    {
        var o = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(o.TimeoutSec));
        try
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.UserAgent.ParseAdd(o.UserAgent);
            request.Headers.Accept.ParseAdd("application/json");
            if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (BoardAnswer<T>.Fail(JobSourceFailure.NotFound, $"Board not found (check the {board} board details)"), null);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var after = response.Headers.RetryAfter;
                return (BoardAnswer<T>.Fail(JobSourceFailure.RateLimited, $"{board} answered 429 (rate limited)"),
                    after?.Delta ?? (after?.Date - DateTimeOffset.UtcNow));
            }
            if (!response.IsSuccessStatusCode)
                return (BoardAnswer<T>.Fail(status >= 500 ? JobSourceFailure.ServerError : JobSourceFailure.BadResponse, $"{board} answered {status}"), null);

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            return (new BoardAnswer<T>(read(doc.RootElement)), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return (BoardAnswer<T>.Fail(JobSourceFailure.Timeout, $"No answer within {o.TimeoutSec} s"), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return (BoardAnswer<T>.Fail(JobSourceFailure.Network, $"Connection problem: {ex.Message}"), null);
        }
        catch (JsonException)
        {
            return (BoardAnswer<T>.Fail(JobSourceFailure.BadResponse, $"The answer of {board} was not in the expected form"), null);
        }
    }
}
