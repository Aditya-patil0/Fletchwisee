using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnsubscribeReasonsAndUsersExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges");

            migrationBuilder.AddColumn<string>(
                name: "unsubscribe_note",
                table: "users",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unsubscribe_reason",
                table: "users",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_unsubscribe_reason",
                table: "users",
                sql: "unsubscribe_reason IS NULL OR unsubscribe_reason IN ('found_job', 'too_many_emails', 'jobs_do_not_fit', 'other_site', 'other')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges",
                sql: "purpose IN ('admin_grant', 'admin_remove', 'user_disable', 'users_export')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_users_unsubscribe_reason",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges");

            migrationBuilder.Sql("DELETE FROM otp_challenges WHERE purpose = 'users_export';");

            migrationBuilder.DropColumn(
                name: "unsubscribe_note",
                table: "users");

            migrationBuilder.DropColumn(
                name: "unsubscribe_reason",
                table: "users");

            migrationBuilder.AddCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges",
                sql: "purpose IN ('admin_grant', 'admin_remove', 'user_disable')");
        }
    }
}
