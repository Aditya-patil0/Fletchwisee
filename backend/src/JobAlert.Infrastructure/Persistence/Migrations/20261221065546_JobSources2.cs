using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    public partial class JobSources2 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_job_apis_code",
                table: "job_apis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_job_apis_last_status",
                table: "job_apis");

            migrationBuilder.DropIndex(
                name: "ix_companies_ats_type_ats_slug",
                table: "companies");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies");

            migrationBuilder.AddColumn<int>(
                name: "monthly_limit",
                table: "job_apis",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ats_host",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ats_site",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "job_api_calls",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    month = table.Column<DateOnly>(type: "date", nullable: false),
                    calls = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_api_calls", x => new { x.code, x.month });
                    table.CheckConstraint("ck_job_api_calls_calls", "calls >= 0");
                    table.ForeignKey(
                        name: "fk_job_api_calls_job_apis_code",
                        column: x => x.code,
                        principalTable: "job_apis",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_apis_code",
                table: "job_apis",
                sql: "code IN ('greenhouse','lever','ashby','smartrecruiters','workday','adzuna','google_jobs','jsearch','bright_data')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_apis_last_status",
                table: "job_apis",
                sql: "last_status IS NULL OR last_status IN ('ok','failed','limit')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_apis_monthly_limit",
                table: "job_apis",
                sql: "monthly_limit IS NULL OR monthly_limit > 0");

            migrationBuilder.CreateIndex(
                name: "ix_companies_ats_type_ats_slug_ats_site",
                table: "companies",
                columns: new[] { "ats_type", "ats_slug", "ats_site" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies",
                sql: "ats_type IN ('greenhouse','lever','ashby','smartrecruiters','workday','api')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_workday",
                table: "companies",
                sql: "ats_type <> 'workday' OR (ats_host IS NOT NULL AND ats_site IS NOT NULL)");

            migrationBuilder.Sql(
                """
                INSERT INTO job_apis (code, calls_per_run)
                VALUES ('lever', 0), ('ashby', 0), ('smartrecruiters', 0), ('workday', 0), ('bright_data', 55);

                UPDATE job_apis SET calls_per_run = 25 WHERE code = 'adzuna' AND calls_per_run = 40;

                UPDATE job_apis a SET monthly_limit = d.monthly_limit
                FROM (VALUES ('adzuna', 2500), ('google_jobs', 250), ('jsearch', 100), ('bright_data', 5000)) AS d(code, monthly_limit)
                WHERE a.code = d.code;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE companies SET ats_slug = 'board-' || id, ats_type = 'api'
                WHERE ats_type IN ('lever', 'ashby', 'smartrecruiters', 'workday');

                DELETE FROM job_apis WHERE code IN ('lever', 'ashby', 'smartrecruiters', 'workday', 'bright_data');
                UPDATE job_apis SET last_status = NULL, last_error = NULL WHERE last_status = 'limit';
                UPDATE job_apis SET calls_per_run = 40 WHERE code = 'adzuna' AND calls_per_run = 25;
                """);

            migrationBuilder.DropTable(
                name: "job_api_calls");

            migrationBuilder.DropCheckConstraint(
                name: "ck_job_apis_code",
                table: "job_apis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_job_apis_last_status",
                table: "job_apis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_job_apis_monthly_limit",
                table: "job_apis");

            migrationBuilder.DropIndex(
                name: "ix_companies_ats_type_ats_slug_ats_site",
                table: "companies");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies");

            migrationBuilder.DropCheckConstraint(
                name: "ck_companies_workday",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "monthly_limit",
                table: "job_apis");

            migrationBuilder.DropColumn(
                name: "ats_host",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "ats_site",
                table: "companies");

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_apis_code",
                table: "job_apis",
                sql: "code IN ('greenhouse','adzuna','google_jobs','jsearch')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_apis_last_status",
                table: "job_apis",
                sql: "last_status IS NULL OR last_status IN ('ok','failed')");

            migrationBuilder.CreateIndex(
                name: "ix_companies_ats_type_ats_slug",
                table: "companies",
                columns: new[] { "ats_type", "ats_slug" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_companies_ats_type",
                table: "companies",
                sql: "ats_type IN ('greenhouse','api')");
        }
    }
}
