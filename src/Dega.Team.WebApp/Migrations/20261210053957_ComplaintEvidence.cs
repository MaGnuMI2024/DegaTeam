using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dega.Team.WebApp.Migrations
{
    /// <inheritdoc />
    public partial class ComplaintEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserComplaintEvidence",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ComplaintId = table.Column<int>(type: "INTEGER", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserComplaintEvidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserComplaintEvidence_UserComplaints_ComplaintId",
                        column: x => x.ComplaintId,
                        principalTable: "UserComplaints",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserComplaintEvidence_ComplaintId",
                table: "UserComplaintEvidence",
                column: "ComplaintId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserComplaintEvidence");
        }
    }
}
