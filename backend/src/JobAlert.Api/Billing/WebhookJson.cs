using System.Text.Json;

namespace JobAlert.Api.Billing;

/// <summary>Small readers for Razorpay's event bodies. A missing or differently typed field gives null, never an exception.</summary>
internal static class WebhookJson
{
    public static JsonElement? Find(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        }
        return element.ValueKind == JsonValueKind.Object ? element : null;
    }

    public static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    public static long? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number : null;

    public static DateTimeOffset? Unix(JsonElement element, string name) =>
        Number(element, name) is { } seconds and > 0 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    /// <summary>Cuts text to the length of its column, so a long error from the provider never fails the save.</summary>
    public static string? Shorten(string? text, int max) =>
        text is null ? null : text.Length <= max ? text : text[..max];
}
