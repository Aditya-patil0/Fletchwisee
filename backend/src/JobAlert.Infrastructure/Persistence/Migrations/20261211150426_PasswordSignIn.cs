using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PasswordSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "google_sub",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "password_changed_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "password_hash",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "username",
                table: "users",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_username",
                table: "users",
                column: "username",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_sign_in",
                table: "users",
                sql: "google_sub IS NOT NULL OR password_hash IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_username_lowercase",
                table: "users",
                sql: "username = lower(username)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_username",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_sign_in",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_username_lowercase",
                table: "users");

            migrationBuilder.DropColumn(
                name: "password_changed_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "password_hash",
                table: "users");

            migrationBuilder.DropColumn(
                name: "username",
                table: "users");

            // The old schema needs a unique Google id for everyone. Password-only users get a placeholder that
            // matches no Google account, so their data is kept, but they cannot sign in.
            migrationBuilder.Sql("UPDATE users SET google_sub = 'none-' || id WHERE google_sub IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "google_sub",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);
        }
    }
}
