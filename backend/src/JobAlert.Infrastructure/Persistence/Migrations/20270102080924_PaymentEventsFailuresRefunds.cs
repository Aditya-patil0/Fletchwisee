using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentEventsFailuresRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_checkouts");

            migrationBuilder.AddColumn<short>(
                name: "attempts",
                table: "webhook_events",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "event_created_at",
                table: "webhook_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "event_type",
                table: "webhook_events",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "note",
                table: "webhook_events",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_id",
                table: "webhook_events",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "processed_at",
                table: "webhook_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "webhook_events",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "processed");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "failed_at",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "failure_code",
                table: "payments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "failure_notice_sent_at",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "failure_reason",
                table: "payments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_event_at",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "payment_refunds",
                columns: table => new
                {
                    provider_refund_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    provider_payment_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount_paise = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false, defaultValue: "INR"),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    speed = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    event_created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    raw_payload = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_refunds", x => x.provider_refund_id);
                    table.CheckConstraint("ck_payment_refunds_amount_paise", "amount_paise >= 0");
                    table.CheckConstraint("ck_payment_refunds_status", "status IN ('created', 'processed', 'failed')");
                    table.ForeignKey(
                        name: "fk_payment_refunds_payments_payment_id",
                        column: x => x.payment_id,
                        principalTable: "payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_webhook_events_payment_id",
                table: "webhook_events",
                column: "payment_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_webhook_events_status",
                table: "webhook_events",
                sql: "status IN ('received', 'processed', 'ignored', 'failed')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_status",
                table: "payments",
                sql: "status IN ('failed', 'review', 'captured', 'partially_refunded', 'refunded')");

            migrationBuilder.CreateIndex(
                name: "ix_payment_refunds_payment_id",
                table: "payment_refunds",
                column: "payment_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_refunds_provider_payment_id",
                table: "payment_refunds",
                column: "provider_payment_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payment_refunds");

            migrationBuilder.DropIndex(
                name: "ix_webhook_events_payment_id",
                table: "webhook_events");

            migrationBuilder.DropCheckConstraint(
                name: "ck_webhook_events_status",
                table: "webhook_events");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_status",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "attempts",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "event_created_at",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "event_type",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "note",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "payment_id",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "processed_at",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "status",
                table: "webhook_events");

            migrationBuilder.DropColumn(
                name: "failed_at",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "failure_code",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "failure_notice_sent_at",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "failure_reason",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "last_event_at",
                table: "payments");

            migrationBuilder.CreateTable(
                name: "billing_checkouts",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    provider_plan_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    provider_subscription_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_checkouts", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_billing_checkouts_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }
    }
}
