using System.Net;
using System.Net.Http.Json;
using JobAlert.Api.Auth;
using JobAlert.Core.Email;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

/// <summary>The API on a real database, with Google replaced. The token text is the key in <see cref="Accounts"/>.</summary>
public class ApiFactory(string connectionString, string environment = "Development") : WebApplicationFactory<Program>
{
    public const string JwtKey = "a-test-signing-key-of-more-than-32-characters";

    public Dictionary<string, GoogleIdentity> Accounts { get; } = new()
    {
        ["asha"] = new("sub-asha", "asha@example.com", "Asha Rao", "https://example.com/asha.png"),
        ["owner"] = new("sub-owner", "owner@example.com", "Owner", null),
    };

    /// <summary>The emails the API sent.</summary>
    public FakeEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Encryption:Key", Convert.ToBase64String(new byte[32]));
        builder.UseSetting("Admin:Emails", "someone@example.com, Owner@Example.com");
        builder.UseSetting("Email:Smtp:Password", "smtp-secret");
        builder.UseSetting("Email:FromAddress", "alerts@example.com");
        builder.UseSetting("Email:MessageIdDomain", "example.com");
        builder.UseSetting("App:PublicUrl", "https://fletchwise.example/");
        builder.ConfigureTestServices(services => services
            .AddSingleton<IGoogleTokenVerifier>(new FakeGoogle(Accounts))
            .AddSingleton<IEmailSender>(Emails));
    }

    public AppDbContext NewContext() => PostgresFixture.NewContext(connectionString);

    /// <summary>A client with the session cookie of the given account.</summary>
    public async Task<HttpClient> SignedInClientAsync(string account)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/google", new { credential = account });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    public sealed class FakeEmailSender : IEmailSender
    {
        public List<OutgoingEmail> Sent { get; } = [];

        public SendResult Result { get; set; } = SendResult.Accepted();

        public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
        {
            Sent.Add(email);
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeGoogle(Dictionary<string, GoogleIdentity> accounts) : IGoogleTokenVerifier
    {
        public Task<GoogleIdentity?> VerifyAsync(string idToken) => Task.FromResult(accounts.GetValueOrDefault(idToken));
    }
}
