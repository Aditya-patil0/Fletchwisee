using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace JobAlert.Workers.Tests;

/// <summary>The SeedCompanies migration: the starter list of companies, and undoing it.</summary>
[Collection(PostgresCollection.Name)]
public class SeedCompaniesTests(PostgresFixture pg)
{
    private const string Before = "AdminAlerts"; // the migration before SeedCompanies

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
    public async Task Adds_the_starter_companies_once_each()
    {
        var (db, migrator) = await SetUpAsync();
        await migrator.MigrateAsync();

        var companies = await db.Companies.AsNoTracking().ToListAsync();
        Assert.True(companies.Count >= 40);
        Assert.Equal(companies.Count, companies.Select(c => c.AtsSlug).Distinct().Count());
        Assert.Equal(companies.Count, companies.Select(c => c.Name.ToLowerInvariant()).Distinct().Count());
        Assert.All(companies, c =>
        {
            Assert.Equal("greenhouse", c.AtsType);
            Assert.True(c.IsActive);
            Assert.Null(c.LastFetchedAt);
            Assert.Equal(c.AtsSlug, c.AtsSlug.ToLowerInvariant());
        });
        Assert.Equal(2, companies.Single(c => c.AtsSlug == "stripe").CompanyTypeId); // product-based
        Assert.Equal(3, companies.Single(c => c.AtsSlug == "databricks").CompanyTypeId); // startup
    }

    [Fact]
    public async Task Leaves_a_company_that_is_already_there_as_it_is()
    {
        var (db, migrator) = await SetUpAsync();
        await db.Database.ExecuteSqlAsync($"INSERT INTO companies (name, ats_slug, company_type_id, is_active) VALUES ('Stripe, Inc.', 'stripe', 1, false)");

        await migrator.MigrateAsync();

        var stripe = await db.Companies.AsNoTracking().SingleAsync(c => c.AtsSlug == "stripe");
        Assert.Equal(("Stripe, Inc.", (short)1, false), (stripe.Name, stripe.CompanyTypeId, stripe.IsActive));
    }

    [Fact]
    public async Task Undoing_it_removes_only_companies_that_were_never_fetched()
    {
        var (db, migrator) = await SetUpAsync();
        await migrator.MigrateAsync();
        var seeded = await db.Companies.CountAsync();
        db.Companies.Add(new Company { Name = "Acme", AtsSlug = "acme", CompanyTypeId = 2 });
        await db.Companies.Where(c => c.AtsSlug == "stripe").ExecuteUpdateAsync(s => s.SetProperty(c => c.LastFetchedAt, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        await migrator.MigrateAsync(Before);

        var left = await db.Companies.AsNoTracking().Select(c => c.AtsSlug).OrderBy(s => s).ToListAsync();
        Assert.Equal(["acme", "stripe"], left); // Stripe has jobs by now, and Acme was never seeded
        Assert.True(seeded > 2);

        await migrator.MigrateAsync(); // and it can be redone
        Assert.Equal(seeded, await db.Companies.CountAsync(c => c.AtsSlug != "acme"));
    }
}
