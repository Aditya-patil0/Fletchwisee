using System.Globalization;
using System.Text.Json;

namespace JobAlert.Infrastructure.Jobs;

/// <summary>Small helpers to read a job from JSON, shared by the Greenhouse client and the job search APIs.</summary>
internal static class JobText
{
    public const int MaxTitle = 500;
    public const int MaxLocation = 300;

    public static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    public static JsonElement? Child(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : null;

    /// <summary>The items of a list, or none when it is missing or something else.</summary>
    public static IEnumerable<JsonElement> List(JsonElement e, string name) =>
        Child(e, name) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];

    /// <summary>A time without a zone counts as UTC.</summary>
    public static DateTimeOffset? Date(JsonElement e, string name) =>
        DateTimeOffset.TryParse(Str(e, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    public static bool IsHttpUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    /// <summary>PostgreSQL text cannot hold a NUL character, and one in a batch would fail the whole batch.</summary>
    public static string? Clean(string? s) => s is null || !s.Contains('\0') ? s : s.Replace("\0", string.Empty);

    public static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
