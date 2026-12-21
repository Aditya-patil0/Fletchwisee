using System.Text;
using JobAlert.Core.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JobAlert.Infrastructure.Security;

/// <summary>
/// Encrypts the keys of the job search APIs with <c>Encryption:Key</c>, so a copy of the database alone does not reveal
/// them. Each value is tied to its API and field.
/// </summary>
public sealed class ApiKeyProtector(IConfiguration configuration, ILogger<ApiKeyProtector> logger)
{
    public void SetAppId(JobApi api, string? value) => api.AppIdEncrypted = Protect(value, api.Code, "app-id");
    public void SetApiKey(JobApi api, string? value) => api.ApiKeyEncrypted = Protect(value, api.Code, "api-key");

    /// <summary>Null when nothing is stored, and when it cannot be read because <c>Encryption:Key</c> was changed.</summary>
    public string? AppId(JobApi api) => Read(api.AppIdEncrypted, api.Code, "app-id");
    public string? ApiKey(JobApi api) => Read(api.ApiKeyEncrypted, api.Code, "api-key");

    private byte[] Key => Convert.FromBase64String(configuration["Encryption:Key"] ?? "");

    private static byte[] Owner(string code, string field) => Encoding.UTF8.GetBytes($"job-api:{code}:{field}");

    private string? Protect(string? value, string code, string field) =>
        string.IsNullOrEmpty(value) ? null : AesText.Protect(Key, value, Owner(code, field));

    private string? Read(string? stored, string code, string field)
    {
        if (stored is null) return null;
        if (AesText.TryRead(Key, stored, Owner(code, field), out var value, out var problem)) return value;
        logger.LogError(problem, "The {Field} of {Api} cannot be read. Was Encryption__Key changed? Enter it again in the admin settings", field, code);
        return null;
    }
}
