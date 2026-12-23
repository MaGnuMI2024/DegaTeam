using Dega.Team.WebApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261222190000_EventSubmissions")]
public sealed class EventSubmissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EventSubmissions",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Title = table.Column<string>(type: "TEXT", maxLength: 250, nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                EventDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                Location = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 6000, nullable: false),
                ImageUrl = table.Column<string>(type: "TEXT", maxLength: 1500, nullable: false),
                SourceUrl = table.Column<string>(type: "TEXT", maxLength: 1500, nullable: false),
                SubmittedByUserId = table.Column<string>(type: "TEXT", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                ReviewComment = table.Column<string>(type: "TEXT", maxLength: 1200, nullable: false),
                SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                ReviewedByUserId = table.Column<string>(type: "TEXT", nullable: true),
                PublishedEventId = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_EventSubmissions", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_EventSubmissions_Status_SubmittedAt",
            table: "EventSubmissions",
            columns: new[] { "Status", "SubmittedAt" });
        migrationBuilder.CreateIndex(
            name: "IX_EventSubmissions_SubmittedByUserId",
            table: "EventSubmissions",
            column: "SubmittedByUserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "EventSubmissions");
}
