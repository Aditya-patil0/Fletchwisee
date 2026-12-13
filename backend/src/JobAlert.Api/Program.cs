using JobAlert.Api.Admin;
using JobAlert.Api.Auth;
using JobAlert.Api.Billing;
using JobAlert.Api.Profile;
using JobAlert.Infrastructure;
using JobAlert.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSignIn(builder.Configuration);
builder.Services.AddProfile(builder.Configuration);
builder.Services.AddAdmin();
builder.Services.AddBilling();

if (builder.Configuration.GetValue<bool>("Workers:Enabled"))
{
    // Registers startup recovery first, then the fetch and notify workers.
    builder.Services.AddJobAlertWorkers(builder.Configuration);
}

var app = builder.Build();
app.Services.GetRequiredService<DummyPassword>(); // takes a moment to make, so not during a request

app.UseForwardedHeaders(); // first, so the rate limits see the client's address
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
// Same check, reachable through the nginx /api/ proxy.
app.MapGet("/api/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();

app.Run();

// Exposed so WebApplicationFactory<Program> can be used from the test project.
public partial class Program;
