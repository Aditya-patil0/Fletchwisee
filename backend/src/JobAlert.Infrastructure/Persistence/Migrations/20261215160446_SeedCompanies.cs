using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Data only, no schema change. Adds 48 companies with a public Greenhouse job board, so a new install has
    /// something to fetch: product-based and startup companies, each checked against the Greenhouse board API.
    /// A company that already exists (same name or board slug) is left as it is. Admins still add, edit or stop
    /// companies in the admin pages; the seeded rows are ordinary rows.
    /// </summary>
    /// <inheritdoc />
    public partial class SeedCompanies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO companies (name, ats_slug, company_type_id) VALUES
                  ('Stripe', 'stripe', 2),
                  ('Airbnb', 'airbnb', 2),
                  ('Cloudflare', 'cloudflare', 2),
                  ('Databricks', 'databricks', 3),
                  ('Datadog', 'datadog', 2),
                  ('Coinbase', 'coinbase', 2),
                  ('Figma', 'figma', 2),
                  ('Discord', 'discord', 2),
                  ('Pinterest', 'pinterest', 2),
                  ('Reddit', 'reddit', 2),
                  ('Lyft', 'lyft', 2),
                  ('Instacart', 'instacart', 2),
                  ('Robinhood', 'robinhood', 2),
                  ('Dropbox', 'dropbox', 2),
                  ('Twilio', 'twilio', 2),
                  ('Okta', 'okta', 2),
                  ('MongoDB', 'mongodb', 2),
                  ('Elastic', 'elastic', 2),
                  ('GitLab', 'gitlab', 2),
                  ('Asana', 'asana', 2),
                  ('Duolingo', 'duolingo', 2),
                  ('Squarespace', 'squarespace', 2),
                  ('Anthropic', 'anthropic', 2),
                  ('Vercel', 'vercel', 2),
                  ('Samsara', 'samsara', 2),
                  ('Toast', 'toast', 2),
                  ('Carta', 'carta', 2),
                  ('Intercom', 'intercom', 2),
                  ('Zscaler', 'zscaler', 2),
                  ('Peloton', 'peloton', 2),
                  ('Roblox', 'roblox', 2),
                  ('The Trade Desk', 'thetradedesk', 2),
                  ('Affirm', 'affirm', 2),
                  ('PagerDuty', 'pagerduty', 2),
                  ('DoorDash', 'doordashusa', 2),
                  ('Brex', 'brex', 3),
                  ('Gusto', 'gusto', 3),
                  ('Airtable', 'airtable', 3),
                  ('Mixpanel', 'mixpanel', 3),
                  ('Scale AI', 'scaleai', 3),
                  ('Chime', 'chime', 3),
                  ('Flexport', 'flexport', 3),
                  ('Fivetran', 'fivetran', 3),
                  ('Grafana Labs', 'grafanalabs', 3),
                  ('LaunchDarkly', 'launchdarkly', 3),
                  ('Monzo', 'monzo', 3),
                  ('Razorpay', 'razorpaysoftwareprivatelimited', 3),
                  ('Groww', 'groww', 3)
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
                WHERE ats_slug IN ('stripe', 'airbnb', 'cloudflare', 'databricks', 'datadog', 'coinbase', 'figma', 'discord', 'pinterest', 'reddit', 'lyft', 'instacart', 'robinhood', 'dropbox', 'twilio', 'okta', 'mongodb', 'elastic', 'gitlab', 'asana', 'duolingo', 'squarespace', 'anthropic', 'vercel', 'samsara', 'toast', 'carta', 'intercom', 'zscaler', 'peloton', 'roblox', 'thetradedesk', 'affirm', 'pagerduty', 'doordashusa', 'brex', 'gusto', 'airtable', 'mixpanel', 'scaleai', 'chime', 'flexport', 'fivetran', 'grafanalabs', 'launchdarkly', 'monzo', 'razorpaysoftwareprivatelimited', 'groww')
                  AND last_fetched_at IS NULL
                  AND created_by IS NULL;
                """);
        }
    }
}
