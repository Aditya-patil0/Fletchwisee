using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowOnDemandSlot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_schedule_slot_type",
                table: "notification_schedule");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_schedule_slot_type",
                table: "notification_schedule",
                sql: "slot_type IN ('morning','afternoon','evening','on_demand')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // On-demand rows cannot stay under the old rule. Their emails keep their slot_type; that column has no rule.
            migrationBuilder.Sql("DELETE FROM notification_schedule WHERE slot_type = 'on_demand';");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_schedule_slot_type",
                table: "notification_schedule");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_schedule_slot_type",
                table: "notification_schedule",
                sql: "slot_type IN ('morning','afternoon','evening')");
        }
    }
}
