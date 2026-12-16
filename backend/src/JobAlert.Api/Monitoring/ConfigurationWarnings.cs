namespace JobAlert.Api.Monitoring;

/// <summary>
/// Settings that are fine on a developer's computer but wrong in production. The app still starts (a local run needs
/// them), so they are logged as warnings at startup, once, and only where the workers run.
/// </summary>
public static class ConfigurationWarnings
{
    public static IReadOnlyList<string> Find(IConfiguration configuration)
    {
        var warnings = new List<string>();

        var domain = configuration["Email:MessageIdDomain"]?.Trim();
        if (string.IsNullOrEmpty(domain))
            warnings.Add("Email:MessageIdDomain is empty, so no email is sent. Set it to the authenticated sending domain.");
        else if (IsPlaceholderHost(domain))
            warnings.Add($"Email:MessageIdDomain is '{domain}'. Use the real sending domain, or mail may be treated as spam.");

        if (string.IsNullOrEmpty(configuration["Email:WebhookKey"]))
            warnings.Add("Email:WebhookKey is empty, so the Brevo webhook is off: bounces and spam complaints are not handled.");

        var publicUrl = configuration["App:PublicUrl"]?.Trim();
        if (string.IsNullOrEmpty(publicUrl))
            warnings.Add("App:PublicUrl is empty: the send worker sends nothing without it (unsubscribe links need it).");
        else if (Uri.TryCreate(publicUrl, UriKind.Absolute, out var uri) && IsPlaceholderHost(uri.Host))
            warnings.Add($"App:PublicUrl is '{publicUrl}'. Links in emails would not work for users.");

        var slots = configuration.GetSection("Fetch:SlotTimes").GetChildren().Select(c => c.Value).ToList();
        if (slots.Count > 0 && slots.Distinct().Count() < slots.Count)
            warnings.Add($"Fetch:SlotTimes has repeated times ({string.Join(", ", slots)}). The three fetches would run together; this is for testing only.");

        return warnings;
    }

    private static bool IsPlaceholderHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals("127.0.0.1", StringComparison.Ordinal)
        || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        || host.Equals("example.com", StringComparison.OrdinalIgnoreCase);
}
