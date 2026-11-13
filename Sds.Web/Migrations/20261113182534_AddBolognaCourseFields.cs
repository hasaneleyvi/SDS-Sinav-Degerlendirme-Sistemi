using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddBolognaCourseFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LearningOutcomes_CourseId",
                table: "LearningOutcomes");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "LearningOutcomes",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "LearningOutcomes",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manuel");

            migrationBuilder.AddColumn<int>(
                name: "Credit",
                table: "Courses",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CurriculumSemester",
                table: "Courses",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Ects",
                table: "Courses",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_CourseId_Code",
                table: "LearningOutcomes",
                columns: new[] { "CourseId", "Code" });

            // Mevcut çıktılar: ekranda gördükleri numarayla kod alır (ders içinde OrderNo, sonra Id sırası → ÖÇ1, ÖÇ2…).
            // Böylece eski raporlardaki "ÖÇ3" aynı çıktıyı göstermeye devam eder.
            migrationBuilder.Sql("""
                UPDATE LearningOutcomes
                SET Code = 'ÖÇ' || (
                    SELECT COUNT(*) FROM LearningOutcomes AS o2
                    WHERE o2.CourseId = LearningOutcomes.CourseId
                      AND (o2.OrderNo < LearningOutcomes.OrderNo
                           OR (o2.OrderNo = LearningOutcomes.OrderNo AND o2.Id <= LearningOutcomes.Id)));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LearningOutcomes_CourseId_Code",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "Credit",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "CurriculumSemester",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "Ects",
                table: "Courses");

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_CourseId",
                table: "LearningOutcomes",
                column: "CourseId");
        }
    }
}
