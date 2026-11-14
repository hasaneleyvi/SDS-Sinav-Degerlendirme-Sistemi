using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddQuestionFilesAndBookletQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BookletQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ExamId = table.Column<int>(type: "INTEGER", nullable: false),
                    Booklet = table.Column<string>(type: "TEXT", maxLength: 1, nullable: false),
                    QuestionNo = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    OptionA = table.Column<string>(type: "TEXT", nullable: true),
                    OptionB = table.Column<string>(type: "TEXT", nullable: true),
                    OptionC = table.Column<string>(type: "TEXT", nullable: true),
                    OptionD = table.Column<string>(type: "TEXT", nullable: true),
                    OptionE = table.Column<string>(type: "TEXT", nullable: true),
                    AiAnswer = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    AiPoints = table.Column<decimal>(type: "TEXT", nullable: true),
                    AiStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    AiNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    AiRequestLogId = table.Column<int>(type: "INTEGER", nullable: true),
                    AiModel = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    ApprovedAnswer = table.Column<string>(type: "TEXT", maxLength: 5, nullable: true),
                    ApprovedPoints = table.Column<decimal>(type: "TEXT", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ApprovedByUserId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookletQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BookletQuestions_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExamQuestionFiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ExamId = table.Column<int>(type: "INTEGER", nullable: false),
                    Booklet = table.Column<string>(type: "TEXT", maxLength: 1, nullable: false),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Content = table.Column<byte[]>(type: "BLOB", nullable: false),
                    SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    ExtractedText = table.Column<string>(type: "TEXT", nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamQuestionFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamQuestionFiles_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BookletQuestions_ExamId_Booklet_QuestionNo",
                table: "BookletQuestions",
                columns: new[] { "ExamId", "Booklet", "QuestionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExamQuestionFiles_ExamId_Booklet",
                table: "ExamQuestionFiles",
                columns: new[] { "ExamId", "Booklet" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookletQuestions");

            migrationBuilder.DropTable(
                name: "ExamQuestionFiles");
        }
    }
}
