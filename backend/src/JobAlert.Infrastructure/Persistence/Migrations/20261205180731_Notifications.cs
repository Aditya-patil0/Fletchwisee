using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Notifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notification_schedule",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    local_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false, defaultValue: "idle"),
                    next_run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_schedule", x => x.id);
                    table.CheckConstraint("ck_notification_schedule_pending_next_run", "status <> 'pending' OR next_run_at IS NOT NULL");
                    table.CheckConstraint("ck_notification_schedule_slot_type", "slot_type IN ('morning','afternoon','evening')");
                    table.CheckConstraint("ck_notification_schedule_status", "status IN ('idle','pending','processing','sent','skipped','failed')");
                    table.ForeignKey(
                        name: "fk_notification_schedule_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "email_deliveries",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    schedule_id = table.Column<long>(type: "bigint", nullable: true),
                    slot_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    local_date = table.Column<DateOnly>(type: "date", nullable: false),
                    plan_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    job_count = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false, defaultValue: "queued"),
                    provider_message_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_email_deliveries", x => x.id);
                    table.CheckConstraint("ck_email_deliveries_status", "status IN ('queued','sent','failed','bounced','complained')");
                    table.ForeignKey(
                        name: "fk_email_deliveries_notification_schedules_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "notification_schedule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_email_deliveries_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_job_deliveries",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<long>(type: "bigint", nullable: false),
                    delivery_id = table.Column<long>(type: "bigint", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_job_deliveries", x => new { x.user_id, x.job_id });
                    table.ForeignKey(
                        name: "fk_user_job_deliveries_email_deliveries_delivery_id",
                        column: x => x.delivery_id,
                        principalTable: "email_deliveries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_job_deliveries_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_job_deliveries_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_provider_message_id",
                table: "email_deliveries",
                column: "provider_message_id");

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_schedule_id",
                table: "email_deliveries",
                column: "schedule_id");

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_user_id_queued_at",
                table: "email_deliveries",
                columns: new[] { "user_id", "queued_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_user_id_slot_type_local_date",
                table: "email_deliveries",
                columns: new[] { "user_id", "slot_type", "local_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_schedule_locked_at",
                table: "notification_schedule",
                column: "locked_at",
                filter: "status = 'processing'");

            migrationBuilder.CreateIndex(
                name: "ix_notification_schedule_next_run_at",
                table: "notification_schedule",
                column: "next_run_at",
                filter: "status = 'pending'");

            migrationBuilder.CreateIndex(
                name: "ix_notification_schedule_user_id_slot_type",
                table: "notification_schedule",
                columns: new[] { "user_id", "slot_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_job_deliveries_delivery_id",
                table: "user_job_deliveries",
                column: "delivery_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_job_deliveries_job_id",
                table: "user_job_deliveries",
                column: "job_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_job_deliveries");

            migrationBuilder.DropTable(
                name: "email_deliveries");

            migrationBuilder.DropTable(
                name: "notification_schedule");
        }
    }
}
