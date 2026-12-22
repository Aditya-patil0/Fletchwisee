using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowAdminGrantOtp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges");

            migrationBuilder.AddCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges",
                sql: "purpose IN ('admin_grant', 'admin_remove', 'user_disable')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old rule rejects the new purpose, so those rows go first (they are only codes).
            migrationBuilder.Sql("DELETE FROM otp_challenges WHERE purpose = 'admin_grant';");

            migrationBuilder.DropCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges");

            migrationBuilder.AddCheckConstraint(
                name: "ck_otp_challenges_purpose",
                table: "otp_challenges",
                sql: "purpose IN ('admin_remove', 'user_disable')");
        }
    }
}
