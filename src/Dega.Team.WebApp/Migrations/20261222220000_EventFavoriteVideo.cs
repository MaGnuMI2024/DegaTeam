using Dega.Team.WebApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261222220000_EventFavoriteVideo")]
public sealed class EventFavoriteVideo : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(
            name: "VideoUrl",
            table: "EventFavorites",
            type: "TEXT",
            maxLength: 1500,
            nullable: false,
            defaultValue: "");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "VideoUrl", table: "EventFavorites");
}
