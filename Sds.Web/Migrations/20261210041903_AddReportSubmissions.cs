using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddReportSubmissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReportSubmissions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CourseId = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    SubmittedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SubmissionCount = table.Column<int>(type: "INTEGER", nullable: false),
                    RevisionNote = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    RevisionRequestedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    RevisionRequestedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReportSubmissions_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReportSubmissions_Users_RevisionRequestedByUserId",
                        column: x => x.RevisionRequestedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReportSubmissions_Users_SubmittedByUserId",
                        column: x => x.SubmittedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReportSubmissions_CourseId",
                table: "ReportSubmissions",
                column: "CourseId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReportSubmissions_RevisionRequestedByUserId",
                table: "ReportSubmissions",
                column: "RevisionRequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportSubmissions_SubmittedByUserId",
                table: "ReportSubmissions",
                column: "SubmittedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReportSubmissions");
        }
    }
}
