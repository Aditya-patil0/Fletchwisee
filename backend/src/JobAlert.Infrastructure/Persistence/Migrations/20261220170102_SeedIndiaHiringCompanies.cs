using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Data only, no schema change. Adds 10 companies with a public Greenhouse job board and open jobs in India,
    /// because most of the starter list from SeedCompanies hires in the US and Europe, so users who want India
    /// got few matches. Each board was checked against the Greenhouse board API and had jobs in Indian cities
    /// (Bengaluru, Hyderabad, Pune, Noida). A company that already exists (same name or board slug) is left as it
    /// is. Admins can still edit or stop these in the admin pages; they are ordinary rows.
    /// </summary>
    /// <inheritdoc />
    public partial class SeedIndiaHiringCompanies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // company_type_id: 2 = Product-based, 3 = Startup.
            migrationBuilder.Sql(
                """
                INSERT INTO companies (name, ats_slug, company_type_id) VALUES
                  ('Pure Storage', 'purestorage', 2),
                  ('Rubrik', 'rubrik', 2),
                  ('Netskope', 'netskope', 2),
                  ('Druva', 'druva', 2),
                  ('6sense', '6sense', 2),
                  ('Tide', 'tide', 3),
                  ('Sumo Logic', 'sumologic', 2),
                  ('New Relic', 'newrelic', 2),
                  ('JFrog', 'jfrog', 2),
                  ('ZoomInfo', 'zoominfo', 2)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only rows that were never fetched and that nobody created by hand. A company that has been fetched
            // has jobs, which would go with it, so it stays.
            migrationBuilder.Sql(
                """
                DELETE FROM companies
                WHERE ats_slug IN ('purestorage', 'rubrik', 'netskope', 'druva', '6sense', 'tide', 'sumologic', 'newrelic', 'jfrog', 'zoominfo')
                  AND last_fetched_at IS NULL
                  AND created_by IS NULL;
                """);
        }
    }
}
