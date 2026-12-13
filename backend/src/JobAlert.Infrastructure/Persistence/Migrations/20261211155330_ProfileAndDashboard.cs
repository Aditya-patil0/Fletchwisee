using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProfileAndDashboard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "city",
                table: "users",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "linkedin_url",
                table: "users",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone_country",
                table: "users",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "phone_on_whatsapp",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "photo",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_primary",
                table: "user_roles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string[]>(
                name: "dream_companies",
                table: "user_preferences",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "experience",
                table: "user_preferences",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "qualification",
                table: "user_preferences",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_jobs",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<long>(type: "bigint", nullable: false),
                    is_saved = table.Column<bool>(type: "boolean", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_jobs", x => new { x.user_id, x.job_id });
                    table.CheckConstraint("ck_user_jobs_marked", "is_saved OR applied_at IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_user_jobs_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_jobs_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "company_types",
                columns: new[] { "id", "code", "name" },
                values: new object[] { (short)4, "gcc", "GCC" });

            migrationBuilder.CreateIndex(
                name: "ix_user_jobs_job_id",
                table: "user_jobs",
                column: "job_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_jobs");

            // Rows that use the GCC type would stop its deletion below.
            migrationBuilder.Sql("DELETE FROM user_company_types WHERE company_type_id = 4;");
            migrationBuilder.Sql("UPDATE companies SET company_type_id = 2 WHERE company_type_id = 4;");

            migrationBuilder.DeleteData(
                table: "company_types",
                keyColumn: "id",
                keyValue: (short)4);

            migrationBuilder.DropColumn(
                name: "city",
                table: "users");

            migrationBuilder.DropColumn(
                name: "linkedin_url",
                table: "users");

            migrationBuilder.DropColumn(
                name: "phone_country",
                table: "users");

            migrationBuilder.DropColumn(
                name: "phone_on_whatsapp",
                table: "users");

            migrationBuilder.DropColumn(
                name: "photo",
                table: "users");

            migrationBuilder.DropColumn(
                name: "is_primary",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "dream_companies",
                table: "user_preferences");

            migrationBuilder.DropColumn(
                name: "experience",
                table: "user_preferences");

            migrationBuilder.DropColumn(
                name: "qualification",
                table: "user_preferences");
        }
    }
}
