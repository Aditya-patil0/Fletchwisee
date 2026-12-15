using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAlert.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds jobs.remote_countries, which the next fetch run fills for every open job, and makes the roles match common
    /// engineering titles: a new role "Software Engineer", and more title keywords for five others. Keywords are only
    /// added, so what an admin changed stays. The jobs of the last 30 days are matched again.
    /// </summary>
    public partial class WidenJobMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "remote_countries",
                table: "jobs",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            // Without an id: an admin may have added roles, so the next number is not known here.
            migrationBuilder.Sql(
                """
                INSERT INTO roles (name, slug, sort_order, title_keywords)
                VALUES ('Software Engineer', 'software-engineer', 5,
                        ARRAY['software engineer', 'software developer', 'software development engineer', 'sde', 'sde1',
                              'sde2', 'sde3', 'swe', 'application developer', 'application engineer', 'staff engineer',
                              'principal engineer', 'member of technical staff'])
                ON CONFLICT DO NOTHING;

                UPDATE roles r
                SET title_keywords = r.title_keywords || ARRAY(SELECT k FROM unnest(x.added) k WHERE k <> ALL (r.title_keywords)),
                    updated_at = now()
                FROM (VALUES
                    ('backend-engineer', ARRAY['java engineer', 'python developer', 'python engineer', 'golang', 'node.js developer']),
                    ('full-stack-engineer', ARRAY['web developer', 'mern']),
                    ('data-scientist', ARRAY['ai engineer', 'applied scientist', 'applied ai', 'generative ai', 'artificial intelligence']),
                    ('devops-engineer', ARRAY['devsecops', 'production engineer', 'reliability engineer']),
                    ('qa-engineer', ARRAY['quality assurance'])
                ) AS x(slug, added)
                WHERE r.slug = x.slug;

                INSERT INTO job_roles (job_id, role_id)
                SELECT DISTINCT j.id, r.id
                FROM roles r
                CROSS JOIN LATERAL unnest(r.title_keywords) kw
                JOIN jobs j ON j.first_seen_at >= now() - interval '30 days'
                           AND j.title_tsv @@ phraseto_tsquery('english', kw)
                WHERE r.is_active
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The keywords and the role stay: admins may have changed them, and users may have chosen the role.
            migrationBuilder.DropColumn(
                name: "remote_countries",
                table: "jobs");
        }
    }
}
