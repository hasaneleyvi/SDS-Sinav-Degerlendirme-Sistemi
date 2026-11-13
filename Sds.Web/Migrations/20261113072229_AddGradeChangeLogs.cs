using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddGradeChangeLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GradeChangeLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ExamId = table.Column<int>(type: "INTEGER", nullable: false),
                    StudentNumber = table.Column<string>(type: "TEXT", nullable: false),
                    Field = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    QuestionNo = table.Column<int>(type: "INTEGER", nullable: true),
                    OldValue = table.Column<decimal>(type: "TEXT", nullable: true),
                    NewValue = table.Column<decimal>(type: "TEXT", nullable: true),
                    OldFinalScore = table.Column<decimal>(type: "TEXT", nullable: true),
                    NewFinalScore = table.Column<decimal>(type: "TEXT", nullable: true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    OperationGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    IsBulk = table.Column<bool>(type: "INTEGER", nullable: false),
                    RevertedLogId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeChangeLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeChangeLogs_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GradeChangeLogs_ExamId_StudentNumber",
                table: "GradeChangeLogs",
                columns: new[] { "ExamId", "StudentNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_GradeChangeLogs_OperationGroupId",
                table: "GradeChangeLogs",
                column: "OperationGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeChangeLogs_RevertedLogId",
                table: "GradeChangeLogs",
                column: "RevertedLogId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GradeChangeLogs");
        }
    }
}
