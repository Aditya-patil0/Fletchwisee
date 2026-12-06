using JobAlert.Infrastructure;
using JobAlert.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddInfrastructure(builder.Configuration);

if (builder.Configuration.GetValue<bool>("Workers:Enabled"))
{
    // Registers startup recovery first, then the fetch and notify workers.
    builder.Services.AddJobAlertWorkers(builder.Configuration);
}

var app = builder.Build();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
// Same check, reachable through the nginx /api/ proxy.
app.MapGet("/api/health", () => Results.Ok(new { status = "healthy" }));

app.Run();

// Exposed so WebApplicationFactory<Program> can be used from the test project.
public partial class Program;
