using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePlanPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: (short)2,
                column: "price_inr",
                value: 399);

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: (short)3,
                column: "price_inr",
                value: 799);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: (short)2,
                column: "price_inr",
                value: 200);

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: (short)3,
                column: "price_inr",
                value: 1000);
        }
    }
}
