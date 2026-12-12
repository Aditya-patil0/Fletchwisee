using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Google is the only way to sign in again. Drops the username and the password columns; the hashes are gone for
    /// good. google_sub stays nullable: an account made with a password keeps its data, and its owner gets in by
    /// signing in with Google under the same email, which adds the Google id to it.
    /// </summary>
    public partial class RemovePasswordSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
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

            // An undo gave accounts without a Google id the placeholder 'none-<id>'. Make them empty again, so the
            // owner's Google account is linked by email at the next sign-in. Real Google ids are digits only.
            migrationBuilder.Sql("UPDATE users SET google_sub = NULL WHERE google_sub LIKE 'none-%';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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

            // The password hashes cannot come back, so accounts without a Google id get a placeholder that matches no
            // Google account. Their data is kept, but they cannot sign in until an admin fixes the row.
            migrationBuilder.Sql("UPDATE users SET google_sub = 'none-' || id WHERE google_sub IS NULL;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_sign_in",
                table: "users",
                sql: "google_sub IS NOT NULL OR password_hash IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_username_lowercase",
                table: "users",
                sql: "username = lower(username)");
        }
    }
}
