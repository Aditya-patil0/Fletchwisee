using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Undoing RemovePasswordSignIn gives accounts without a Google id the placeholder 'none-&lt;id&gt;', and redoing it
    /// left that in place, so the owner could never be linked to Google by email. This clears it. Real Google ids are
    /// digits only, so nothing else matches.
    /// </summary>
    public partial class ClearGoogleIdPlaceholders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE users SET google_sub = NULL WHERE google_sub LIKE 'none-%';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: an empty Google id is what such an account has after RemovePasswordSignIn.
        }
    }
}
