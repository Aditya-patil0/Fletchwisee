using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace JobAlert.Workers.Tests;

/// <summary>The SeedIndiaHiringCompanies migration: ten more companies that hire in India, and undoing it.</summary>
[Collection(PostgresCollection.Name)]
public class SeedIndiaHiringCompaniesTests(PostgresFixture pg)
{
    private const string Before = "BillingCheckouts"; // the migration before SeedIndiaHiringCompanies

    private static readonly string[] Slugs =
        ["purestorage", "rubrik", "netskope", "druva", "6sense", "tide", "sumologic", "newrelic", "jfrog", "zoominfo"];

    // The fixture clears the seeded companies, so each test starts at the latest schema with none.
    private async Task<(JobAlert.Infrastructure.Persistence.AppDbContext Db, IMigrator Migrator)> SetUpAsync()
    {
        var db = PostgresFixture.NewContext(await pg.CreateDatabaseAsync());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        Assert.Equal(0, await db.Companies.CountAsync());
        return (db, migrator);
    }

    [Fact]
    public async Task Adds_ten_companies_with_a_greenhouse_board_once_each()
    {
        var (db, migrator) = await SetUpAsync();
        await migrator.MigrateAsync();

        var added = await db.Companies.AsNoTracking().Where(c => Slugs.Contains(c.AtsSlug)).ToListAsync();
        Assert.Equal(10, added.Count);
        Assert.Equal(Slugs.Order(), added.Select(c => c.AtsSlug).Order());
        Assert.Equal(10, added.Select(c => c.Name.ToLowerInvariant()).Distinct().Count());
        Assert.All(added, c =>
        {
            Assert.Equal("greenhouse", c.AtsType);
            Assert.True(c.IsActive);
            Assert.Null(c.LastFetchedAt);
            Assert.Contains(c.CompanyTypeId, new short[] { 2, 3 }); // product-based or startup
        });
        Assert.Equal(3, added.Single(c => c.AtsSlug == "tide").CompanyTypeId);
    }

    [Fact]
    public async Task Leaves_a_company_that_is_already_there_as_it_is()
    {
        var (db, migrator) = await SetUpAsync();
        await db.Database.ExecuteSqlAsync($"INSERT INTO companies (name, ats_slug, company_type_id, is_active) VALUES ('Rubrik, Inc.', 'rubrik', 1, false)");

        await migrator.MigrateAsync();

        var rubrik = await db.Companies.AsNoTracking().SingleAsync(c => c.AtsSlug == "rubrik");
        Assert.Equal(("Rubrik, Inc.", (short)1, false), (rubrik.Name, rubrik.CompanyTypeId, rubrik.IsActive));
    }

    [Fact]
    public async Task Undoing_it_removes_only_companies_that_were_never_fetched()
    {
        var (db, migrator) = await SetUpAsync();
        await migrator.MigrateAsync();
        db.Companies.Add(new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2 });
        await db.Companies.Where(c => c.AtsSlug == "netskope").ExecuteUpdateAsync(s => s.SetProperty(c => c.LastFetchedAt, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        await migrator.MigrateAsync(Before);

        var left = await db.Companies.AsNoTracking().Where(c => c.AtsSlug == "acme" || Slugs.Contains(c.AtsSlug))
            .Select(c => c.AtsSlug).OrderBy(s => s).ToListAsync();
        Assert.Equal(["acme", "netskope"], left); // Netskope has jobs by now, and Acme was never seeded

        await migrator.MigrateAsync(); // and it can be redone
        Assert.Equal(10, await db.Companies.CountAsync(c => Slugs.Contains(c.AtsSlug)));
    }
}
