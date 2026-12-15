using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using JobAlert.Infrastructure.Persistence;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261215000000_AddAppleSignIn")]
    public partial class AddAppleSignIn : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "apple_sub",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_apple_sub",
                table: "users",
                column: "apple_sub",
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_apple_sub",
                table: "users");

            migrationBuilder.DropColumn(
                name: "apple_sub",
                table: "users");
        }
    }
}
