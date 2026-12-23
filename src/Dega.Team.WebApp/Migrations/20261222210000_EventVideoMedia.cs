using Dega.Team.WebApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261222210000_EventVideoMedia")]
public sealed class EventVideoMedia : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "VideoUrl",
            table: "Events",
            type: "TEXT",
            maxLength: 1500,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "VideoUrl",
            table: "EventSubmissions",
            type: "TEXT",
            maxLength: 1500,
            nullable: false,
            defaultValue: "");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "VideoUrl", table: "Events");
        migrationBuilder.DropColumn(name: "VideoUrl", table: "EventSubmissions");
    }
}
