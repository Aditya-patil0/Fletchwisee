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
builder.Services.AddRateLimits(builder.Configuration);
builder.Services.AddProfile(builder.Configuration);
builder.Services.AddAdmin(builder.Configuration);
builder.Services.AddBilling();
builder.Services.AddScoped<JobAlert.Api.Email.BrevoEvents>(); // the Brevo webhook
builder.Services.AddSingleton<JobAlert.Api.Monitoring.DatabaseHealth>(); // behind /api/health, kept for a few seconds

if (builder.Configuration.GetValue<bool>("Workers:Enabled"))
{
    // Registers startup recovery first, then the fetch and notify workers.
    builder.Services.AddJobAlertWorkers(builder.Configuration);
}

var app = builder.Build();
if (app.Configuration.GetValue<bool>("Workers:Enabled") && !app.Environment.IsDevelopment())
{
    foreach (var warning in JobAlert.Api.Monitoring.ConfigurationWarnings.Find(app.Configuration))
        app.Logger.LogWarning("Configuration: {Warning}", warning);
}
app.UseForwardedHeaders(); // first, so everything after it sees the client's own address
app.UseMiddleware<JobAlert.Api.Monitoring.ApiErrorMiddleware>(); // server errors, for the admin alerts
app.UseAuthentication(); // before the limits, so they count per user, not per office address
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
// Reachable through the nginx /api/ proxy, for an outside uptime monitor. Also checks the database, so the monitor
// sees "down" (503) when the API runs but cannot reach Postgres.
app.MapGet("/api/health", async (JobAlert.Api.Monitoring.DatabaseHealth database, CancellationToken ct) =>
        await database.IsHealthyAsync(ct)
            ? Results.Ok(new { status = "healthy" })
            : Results.Json(new { status = "database unreachable" }, statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.Run();

// Exposed so WebApplicationFactory<Program> can be used from the test project.
public partial class Program;
