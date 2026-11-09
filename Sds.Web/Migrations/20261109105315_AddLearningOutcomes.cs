using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddLearningOutcomes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BookletQuestionMaps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ExamId = table.Column<int>(type: "INTEGER", nullable: false),
                    Booklet = table.Column<string>(type: "TEXT", nullable: false),
                    QuestionNo = table.Column<int>(type: "INTEGER", nullable: false),
                    AQuestionNo = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookletQuestionMaps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BookletQuestionMaps_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LearningOutcomes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CourseId = table.Column<int>(type: "INTEGER", nullable: false),
                    OrderNo = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningOutcomes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LearningOutcomes_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OutcomeQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ExamId = table.Column<int>(type: "INTEGER", nullable: false),
                    LearningOutcomeId = table.Column<int>(type: "INTEGER", nullable: false),
                    QuestionNo = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutcomeQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutcomeQuestions_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OutcomeQuestions_LearningOutcomes_LearningOutcomeId",
                        column: x => x.LearningOutcomeId,
                        principalTable: "LearningOutcomes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BookletQuestionMaps_ExamId_Booklet_AQuestionNo",
                table: "BookletQuestionMaps",
                columns: new[] { "ExamId", "Booklet", "AQuestionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookletQuestionMaps_ExamId_Booklet_QuestionNo",
                table: "BookletQuestionMaps",
                columns: new[] { "ExamId", "Booklet", "QuestionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_CourseId",
                table: "LearningOutcomes",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_OutcomeQuestions_ExamId_LearningOutcomeId_QuestionNo",
                table: "OutcomeQuestions",
                columns: new[] { "ExamId", "LearningOutcomeId", "QuestionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutcomeQuestions_LearningOutcomeId",
                table: "OutcomeQuestions",
                column: "LearningOutcomeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookletQuestionMaps");

            migrationBuilder.DropTable(
                name: "OutcomeQuestions");

            migrationBuilder.DropTable(
                name: "LearningOutcomes");
        }
    }
}
