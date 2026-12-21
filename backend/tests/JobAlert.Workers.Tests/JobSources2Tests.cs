using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace JobAlert.Workers.Tests;

[Collection(PostgresCollection.Name)]
public class JobSources2Tests(PostgresFixture pg)
{
    private const string Before = "JobSearchApis";

    [Theory]
    [InlineData(40, 25)]
    [InlineData(30, 30)]
    public async Task Only_the_old_default_of_adzuna_is_changed(int old, int expected)
    {
        await using var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        Assert.Equal(40, await db.JobApis.Where(a => a.Code == JobApi.Adzuna).Select(a => a.CallsPerRun).SingleAsync());
        await db.JobApis.Where(a => a.Code == JobApi.Adzuna).ExecuteUpdateAsync(set => set.SetProperty(a => a.CallsPerRun, old));

        await migrator.MigrateAsync();

        var adzuna = await db.JobApis.AsNoTracking().SingleAsync(a => a.Code == JobApi.Adzuna);
        Assert.Equal((expected, 2500), (adzuna.CallsPerRun, adzuna.MonthlyLimit));
    }

    [Fact]
    public async Task Undoing_it_keeps_the_companies_of_the_new_boards_as_api_companies()
    {
        await using var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        var migrator = db.GetService<IMigrator>();
        db.Companies.AddRange(
            new Company { Name = "Green", AtsSlug = "acme", CompanyTypeId = 2 },
            new Company { Name = "Campus", AtsType = JobApi.Workday, AtsSlug = "acme", AtsHost = "acme.wd5.myworkdayjobs.com", AtsSite = "Campus", CompanyTypeId = 2 },
            new Company { Name = "Careers", AtsType = JobApi.Workday, AtsSlug = "acme", AtsHost = "acme.wd5.myworkdayjobs.com", AtsSite = "Careers", CompanyTypeId = 2 });
        db.JobApiCalls.Add(new JobApiCalls { Code = JobApi.BrightData, Month = new DateOnly(2026, 12, 1), Calls = 3 });
        await db.SaveChangesAsync();
        await db.JobApis.Where(a => a.Code == JobApi.JSearch).ExecuteUpdateAsync(set => set.SetProperty(a => a.LastStatus, "limit"));

        await migrator.MigrateAsync(Before);

        Assert.Equal([("Campus", "api"), ("Careers", "api"), ("Green", "greenhouse")],
            (await db.Companies.OrderBy(c => c.Name).Select(c => new { c.Name, c.AtsType }).ToListAsync()).Select(c => (c.Name, c.AtsType)));
        Assert.Equal(["adzuna", "google_jobs", "greenhouse", "jsearch"], await db.JobApis.OrderBy(a => a.Code).Select(a => a.Code).ToListAsync());

        await migrator.MigrateAsync();
        Assert.Equal(9, await db.JobApis.CountAsync());
        Assert.Empty(await db.JobApiCalls.ToListAsync());
    }
}
