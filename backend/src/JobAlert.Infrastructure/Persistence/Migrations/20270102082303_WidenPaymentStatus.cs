using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WidenPaymentStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "payments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // "partially_refunded" does not fit 16 characters; it goes back to captured.
            migrationBuilder.Sql("UPDATE payments SET status = 'captured' WHERE status = 'partially_refunded'");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "payments",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);
        }
    }
}
