using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations
{
    /// <inheritdoc />
    public partial class EventTopFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsTop",
                table: "Events",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsTop",
                table: "EventAdminOverrides",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsTop",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "IsTop",
                table: "EventAdminOverrides");
        }
    }
}
