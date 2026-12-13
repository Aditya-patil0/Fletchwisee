using System.Data.Common;
using JobAlert.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace JobAlert.Api.Tests;

/// <summary>Counts the database commands the API runs, to prove that a list needs the same number however much data there is.</summary>
public sealed class CommandCounter : DbCommandInterceptor
{
    public int Count;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
    {
        Interlocked.Increment(ref Count);
        return ValueTask.FromResult(result);
    }
}

public static class QueryCounting
{
    /// <summary>The same API, with every request's DbContext counting its commands in <paramref name="counter"/>.</summary>
    public static WebApplicationFactory<Program> Counting(this ApiFactory api, string connectionString, CommandCounter counter) =>
        api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped(_ =>
            new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(connectionString).UseSnakeCaseNamingConvention().AddInterceptors(counter).Options))));
}
