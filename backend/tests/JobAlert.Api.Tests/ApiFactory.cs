using System.Net;
using System.Net.Http.Json;
using JobAlert.Api.Auth;
using JobAlert.Core.Email;
using JobAlert.Core.Entities;
using JobAlert.Core.Jobs;
using JobAlert.Infrastructure.Persistence;
using JobAlert.Workers.Tests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

/// <summary>The API on a real database, with Google replaced. The token text is the key in <see cref="Accounts"/>.</summary>
public class ApiFactory(string connectionString, string environment = "Development") : WebApplicationFactory<Program>
{
    /// <summary>A test request can name the address it comes from. Without it, the request comes from nginx.</summary>
    public const string PeerHeader = "X-Test-Peer";
    private const string NginxAddress = "172.18.0.4";

    public const string JwtKey = "a-test-signing-key-of-more-than-32-characters";

    public Dictionary<string, GoogleIdentity> Accounts { get; } = new()
    {
        ["asha"] = new("sub-asha", "asha@example.com", "Asha Rao", "https://example.com/asha.png"),
        ["owner"] = new("sub-owner", "owner@example.com", "Owner", null),
    };

    /// <summary>The emails the API sent.</summary>
    public FakeEmailSender Emails { get; } = new();

    /// <summary>The job boards that exist, by slug, with the number of jobs each has. Others answer "not found".</summary>
    public Dictionary<string, int> Boards { get; } = new() { ["stripe"] = 3 };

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
        builder.UseSetting("Proxy:TrustedNetworks", "172.16.0.0/12, 192.168.0.0/16");
        builder.UseSetting("App:PublicUrl", "https://fletchwise.example/");
        builder.ConfigureTestServices(services => services
            .AddSingleton<IGoogleTokenVerifier>(new FakeGoogle(Accounts))
            .AddSingleton<IEmailSender>(Emails)
            .AddSingleton<IJobSource>(new FakeBoards(Boards))
            .AddSingleton<IStartupFilter, PeerAddress>());
    }

    /// <summary>The test server has no network, so this sets the address a request comes from.</summary>
    private sealed class PeerAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress =
                    IPAddress.Parse(context.Request.Headers[PeerHeader].FirstOrDefault() ?? NginxAddress);
                return following(context);
            });
            next(app);
        };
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

    private sealed class FakeBoards(Dictionary<string, int> boards) : IJobSource
    {
        public Task<JobSourceResult> GetJobsAsync(Company company, CancellationToken cancellationToken)
        {
            if (!boards.TryGetValue(company.AtsSlug, out var count))
                return Task.FromResult(JobSourceResult.Fail(JobSourceFailure.NotFound, "No such board."));
            var jobs = Enumerable.Range(1, count)
                .Select(i => new FetchedJob($"{i}", $"Job {i}", null, null, "https://example.com/" + i, null, null, "unknown"))
                .ToList();
            return Task.FromResult(JobSourceResult.Success(jobs));
        }
    }

    private sealed class FakeGoogle(Dictionary<string, GoogleIdentity> accounts) : IGoogleTokenVerifier
    {
        public Task<GoogleIdentity?> VerifyAsync(string idToken) => Task.FromResult(accounts.GetValueOrDefault(idToken));
    }
}
