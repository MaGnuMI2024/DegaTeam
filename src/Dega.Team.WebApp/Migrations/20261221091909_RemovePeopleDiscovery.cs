using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations
{
    /// <inheritdoc />
    public partial class RemovePeopleDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserSwipes");

            migrationBuilder.AddColumn<bool>(
                name: "ShowContacts",
                table: "UserProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(
                """UPDATE "UserProfiles" SET "ShowContacts" = CASE WHEN "ContactsVisibleOnlyToMatches" = 0 THEN 1 ELSE 0 END;""");

            migrationBuilder.DropColumn(
                name: "ContactsVisibleOnlyToMatches",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "IsVisibleInSwipe",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "PrimaryGoal",
                table: "UserProfiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ContactsVisibleOnlyToMatches",
                table: "UserProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsVisibleInSwipe",
                table: "UserProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "PrimaryGoal",
                table: "UserProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                """UPDATE "UserProfiles" SET "ContactsVisibleOnlyToMatches" = CASE WHEN "ShowContacts" = 1 THEN 0 ELSE 1 END;""");

            migrationBuilder.DropColumn(
                name: "ShowContacts",
                table: "UserProfiles");

            migrationBuilder.CreateTable(
                name: "UserSwipes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FromUserId = table.Column<string>(type: "TEXT", nullable: false),
                    IsLike = table.Column<bool>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    ToUserId = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSwipes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserSwipes_FromUserId_ToUserId",
                table: "UserSwipes",
                columns: new[] { "FromUserId", "ToUserId" },
                unique: true);
        }
    }
}
