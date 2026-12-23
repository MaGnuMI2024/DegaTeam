using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations;

public partial class ModeratorApplications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ModeratorApplications",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<string>(type: "TEXT", nullable: false),
                FullName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                GroupName = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Faculty = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                Resume = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                AdminComment = table.Column<string>(type: "TEXT", maxLength: 1200, nullable: false),
                SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                ReviewedByUserId = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_ModeratorApplications", x => x.Id));

        migrationBuilder.CreateTable(
            name: "AdminAuditLogs",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                Action = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                ActorUserId = table.Column<string>(type: "TEXT", nullable: false),
                TargetUserId = table.Column<string>(type: "TEXT", nullable: false),
                Details = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AdminAuditLogs", x => x.Id));

        // Preserve references and favorites while consolidating rows that share the same source identity.
        migrationBuilder.Sql("""
            UPDATE EventSubmissions
            SET PublishedEventId = (
                SELECT MIN(keeper.Id)
                FROM Events duplicate
                JOIN Events keeper ON keeper.ExternalId = duplicate.ExternalId
                WHERE duplicate.Id = EventSubmissions.PublishedEventId
            )
            WHERE PublishedEventId IS NOT NULL;

            DELETE FROM Events
            WHERE ExternalId <> ''
              AND Id NOT IN (
                  SELECT MIN(Id) FROM Events WHERE ExternalId <> '' GROUP BY ExternalId
              );

            UPDATE Events SET ExternalId = 'legacy-empty:' || Id WHERE ExternalId = '';

            CREATE UNIQUE INDEX IF NOT EXISTS IX_Events_ExternalId ON Events (ExternalId);
            """);

        migrationBuilder.CreateIndex("IX_ModeratorApplications_UserId_Status", "ModeratorApplications", new[] { "UserId", "Status" }, unique: true, filter: "\"Status\" = 0");
        migrationBuilder.CreateIndex("IX_ModeratorApplications_Status_SubmittedAt", "ModeratorApplications", new[] { "Status", "SubmittedAt" });
        migrationBuilder.CreateIndex("IX_AdminAuditLogs_TargetUserId_CreatedAt", "AdminAuditLogs", new[] { "TargetUserId", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_Events_ExternalId", table: "Events");
        migrationBuilder.DropTable("ModeratorApplications");
        migrationBuilder.DropTable("AdminAuditLogs");
    }
}
