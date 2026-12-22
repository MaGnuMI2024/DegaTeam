using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileContactLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ContactsVisibleOnlyToMatches",
                table: "UserProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "TelegramUrl",
                table: "UserProfiles",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "VkUrl",
                table: "UserProfiles",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContactsVisibleOnlyToMatches",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "TelegramUrl",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "VkUrl",
                table: "UserProfiles");
        }
    }
}
