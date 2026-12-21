using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The job search APIs (Adzuna, Google Jobs, JSearch) next to Greenhouse. Adds job_apis and job_search_settings with
    /// their first values, which admins change in the app; jobs.source; companies without a board (ats_type 'api') and
    /// their company type "Other". Also adds two roles, and matches the jobs of the last 30 days with them.
    /// </summary>
    public partial class JobSearchApis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies");

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "jobs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "greenhouse");

            migrationBuilder.CreateTable(
                name: "job_apis",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    app_id_encrypted = table.Column<string>(type: "text", nullable: true),
                    api_key_encrypted = table.Column<string>(type: "text", nullable: true),
                    calls_per_run = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    next_position = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    last_calls = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_jobs = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_new_jobs = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    consecutive_failures = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_apis", x => x.code);
                    table.CheckConstraint("ck_job_apis_calls_per_run", "calls_per_run >= 0");
                    table.CheckConstraint("ck_job_apis_code", "code IN ('greenhouse','adzuna','google_jobs','jsearch')");
                    table.CheckConstraint("ck_job_apis_last_status", "last_status IS NULL OR last_status IN ('ok','failed')");
                });

            migrationBuilder.CreateTable(
                name: "job_search_settings",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    search_terms = table.Column<string[]>(type: "text[]", nullable: false),
                    countries = table.Column<string[]>(type: "text[]", nullable: false),
                    locations = table.Column<string[]>(type: "text[]", nullable: false),
                    max_age_days = table.Column<int>(type: "integer", nullable: false),
                    results_per_page = table.Column<int>(type: "integer", nullable: false),
                    keep_days = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_search_settings", x => x.id);
                    table.CheckConstraint("ck_job_search_settings_one_row", "id = 1");
                });

            migrationBuilder.InsertData(
                table: "company_types",
                columns: new[] { "id", "code", "name" },
                values: new object[] { (short)5, "other", "Other" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies",
                sql: "ats_type IN ('greenhouse','api')");

            // The first values. An API without a key is not used, so nothing changes until an admin enters one.
            // Keep them equal to JobSearchSettings.Defaults (a test compares them).
            migrationBuilder.Sql(
                """
                INSERT INTO job_apis (code, calls_per_run)
                VALUES ('greenhouse', 0), ('adzuna', 40), ('google_jobs', 2), ('jsearch', 1);

                INSERT INTO job_search_settings (id, search_terms, countries, locations, max_age_days, results_per_page, keep_days)
                VALUES (1,
                        ARRAY['software developer', 'software engineer', 'java developer', 'full stack developer', 'backend developer',
                              'frontend developer', 'data engineer', 'data analyst', 'devops engineer', 'machine learning engineer',
                              'ai engineer', 'business analyst', 'mobile developer', 'qa engineer'],
                        ARRAY['in', 'us', 'gb', 'ca', 'au', 'sg', 'de', 'nl'],
                        ARRAY['India', 'United States', 'United Kingdom', 'Canada', 'Remote'],
                        3, 50, 14);

                -- Without an id: an admin may have added roles, also one with the same name, which then stays as it is.
                INSERT INTO roles (name, slug, sort_order, title_keywords)
                VALUES ('Data / Business Analyst', 'data-business-analyst', 55,
                        ARRAY['data analyst', 'business analyst', 'product analyst', 'bi analyst', 'bi developer', 'business intelligence',
                              'analytics analyst', 'data analytics', 'reporting analyst', 'mis analyst', 'power bi', 'tableau']),
                       ('AI Engineer', 'ai-engineer', 65,
                        ARRAY['ai engineer', 'ai developer', 'ai/ml', 'ai ml', 'ml engineer', 'machine learning engineer', 'mlops',
                              'applied ai', 'generative ai', 'gen ai', 'genai', 'agentic ai', 'conversational ai', 'llm', 'nlp',
                              'natural language processing', 'computer vision', 'deep learning', 'prompt engineer', 'artificial intelligence'])
                ON CONFLICT DO NOTHING;

                INSERT INTO job_roles (job_id, role_id)
                SELECT DISTINCT j.id, r.id
                FROM roles r
                CROSS JOIN LATERAL unnest(r.title_keywords) kw
                JOIN jobs j ON j.first_seen_at >= now() - interval '30 days'
                           AND j.title_tsv @@ phraseto_tsquery('english', kw)
                WHERE r.is_active AND r.slug IN ('data-business-analyst', 'ai-engineer')
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // What the job search APIs brought goes. The two roles stay: users may have chosen them.
            migrationBuilder.Sql(
                """
                DELETE FROM jobs WHERE source <> 'greenhouse';
                DELETE FROM companies WHERE ats_type = 'api';
                UPDATE companies SET company_type_id = 2 WHERE company_type_id = 5;
                """);

            migrationBuilder.DropTable(
                name: "job_apis");

            migrationBuilder.DropTable(
                name: "job_search_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies");

            migrationBuilder.DeleteData(
                table: "company_types",
                keyColumn: "id",
                keyValue: (short)5);

            migrationBuilder.DropColumn(
                name: "source",
                table: "jobs");

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies",
                sql: "ats_type IN ('greenhouse')");
        }
    }
}
