using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace JobAlert.Workers.Tests;

/// <summary>
/// One PostgreSQL 16 container for the whole test run. Each test gets its own migrated database.
/// Without Docker (for example Podman only), start a Postgres 16 yourself and set TEST_POSTGRES_CONNECTION to its
/// admin connection string; the container is then not started.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly string? _external = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
    private readonly PostgreSqlContainer? _container;

    public PostgresFixture()
    {
        if (string.IsNullOrWhiteSpace(_external)) _container = new PostgreSqlBuilder("postgres:16").Build();
    }

    public Task InitializeAsync() => _container?.StartAsync() ?? Task.CompletedTask;

    public Task DisposeAsync() => _container?.DisposeAsync().AsTask() ?? Task.CompletedTask;

    /// <summary>Creates and migrates a fresh database. Returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = "t_" + Guid.NewGuid().ToString("N");
        // Every test has its own database, so its own connection pool. Idle pooled connections stay open, and a few
        // hundred tests then pass PostgreSQL's limit of 100 ("too many clients already"). No pooling avoids that.
        var cs = new Npgsql.NpgsqlConnectionStringBuilder(_external ?? _container!.GetConnectionString())
        {
            Database = name,
            Pooling = false,
        }.ToString();
        await using var db = NewContext(cs);
        await db.Database.MigrateAsync();
        // The SeedCompanies migration adds a starter list of companies. Tests start from an empty table and add the
        // companies they need, because the fetch worker fetches every active company.
        await db.Companies.ExecuteDeleteAsync();
        return cs;
    }

    public static AppDbContext NewContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options);
}

[CollectionDefinition(Name)]
public class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
