using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentReceiptSentAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "receipt_sent_at",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            // Payments made before receipts existed are marked as done, so no one gets a late receipt for them.
            migrationBuilder.Sql("UPDATE payments SET receipt_sent_at = created_at;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "receipt_sent_at",
                table: "payments");
        }
    }
}
