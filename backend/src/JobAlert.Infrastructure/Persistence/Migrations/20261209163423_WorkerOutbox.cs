using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkerOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_email_deliveries_status",
                table: "email_deliveries");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "email_deliveries",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "ready",
                oldClrType: typeof(string),
                oldType: "character varying(12)",
                oldMaxLength: 12,
                oldDefaultValue: "queued");

            migrationBuilder.AddColumn<short>(
                name: "attempts",
                table: "email_deliveries",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "locked_at",
                table: "email_deliveries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_attempt_at",
                table: "email_deliveries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "total_matches",
                table: "email_deliveries",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.CreateTable(
                name: "job_roles",
                columns: table => new
                {
                    job_id = table.Column<long>(type: "bigint", nullable: false),
                    role_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_roles", x => new { x.job_id, x.role_id });
                    table.ForeignKey(
                        name: "fk_job_roles_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_job_roles_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_locked_at",
                table: "email_deliveries",
                column: "locked_at",
                filter: "status = 'sending'");

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_next_attempt_at",
                table: "email_deliveries",
                column: "next_attempt_at",
                filter: "status = 'ready'");

            // v1 rows with status 'queued' become 'ready' and claimable now, before the new CHECK is added.
            migrationBuilder.Sql("UPDATE email_deliveries SET status = 'ready', next_attempt_at = now() WHERE status = 'queued';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_deliveries_status",
                table: "email_deliveries",
                sql: "status IN ('ready','sending','sent','failed','bounced','complained')");

            migrationBuilder.CreateIndex(
                name: "ix_job_roles_role_id_job_id",
                table: "job_roles",
                columns: new[] { "role_id", "job_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_roles");

            migrationBuilder.DropIndex(
                name: "ix_email_deliveries_locked_at",
                table: "email_deliveries");

            migrationBuilder.DropIndex(
                name: "ix_email_deliveries_next_attempt_at",
                table: "email_deliveries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_email_deliveries_status",
                table: "email_deliveries");

            // v1 has no 'ready' or 'sending': both map back to 'queued' before the old CHECK returns.
            migrationBuilder.Sql("UPDATE email_deliveries SET status = 'queued' WHERE status IN ('ready', 'sending');");

            migrationBuilder.DropColumn(
                name: "attempts",
                table: "email_deliveries");

            migrationBuilder.DropColumn(
                name: "locked_at",
                table: "email_deliveries");

            migrationBuilder.DropColumn(
                name: "next_attempt_at",
                table: "email_deliveries");

            migrationBuilder.DropColumn(
                name: "total_matches",
                table: "email_deliveries");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "email_deliveries",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "queued",
                oldClrType: typeof(string),
                oldType: "character varying(12)",
                oldMaxLength: 12,
                oldDefaultValue: "ready");

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_deliveries_status",
                table: "email_deliveries",
                sql: "status IN ('queued','sent','failed','bounced','complained')");
        }
    }
}
