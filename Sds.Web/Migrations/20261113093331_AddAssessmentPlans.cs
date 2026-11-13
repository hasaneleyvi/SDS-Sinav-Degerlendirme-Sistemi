using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddAssessmentPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Exams_CourseId_ExamType",
                table: "Exams");

            // Mevcut sınavlar (Vize/Final/Büt) sıra no 1 olur; ExamType değerleri aynen kalır
            migrationBuilder.AddColumn<int>(
                name: "Sequence",
                table: "Exams",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "CoursePlanItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CourseId = table.Column<int>(type: "INTEGER", nullable: false),
                    Component = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    WeightPercent = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoursePlanItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CoursePlanItems_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DefaultPlanItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GradingRuleId = table.Column<int>(type: "INTEGER", nullable: false),
                    Component = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    WeightPercent = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DefaultPlanItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DefaultPlanItems_GradingRules_GradingRuleId",
                        column: x => x.GradingRuleId,
                        principalTable: "GradingRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Veri taşıma: her dönemin eski Vize/Final ağırlıkları varsayılan plan satırı olur (0 olan ağırlık satır olmaz).
            // Sütunlar ancak bundan SONRA silinir.
            migrationBuilder.Sql(
                "INSERT INTO DefaultPlanItems (GradingRuleId, Component, Sequence, WeightPercent) " +
                "SELECT Id, 'Vize', 1, MidtermPercent FROM GradingRules WHERE MidtermPercent > 0;");
            migrationBuilder.Sql(
                "INSERT INTO DefaultPlanItems (GradingRuleId, Component, Sequence, WeightPercent) " +
                "SELECT Id, 'Final', 1, FinalPercent FROM GradingRules WHERE FinalPercent > 0;");

            migrationBuilder.DropColumn(
                name: "FinalPercent",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "MidtermPercent",
                table: "GradingRules");

            migrationBuilder.CreateIndex(
                name: "IX_Exams_CourseId_ExamType_Sequence",
                table: "Exams",
                columns: new[] { "CourseId", "ExamType", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CoursePlanItems_CourseId_Component_Sequence",
                table: "CoursePlanItems",
                columns: new[] { "CourseId", "Component", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DefaultPlanItems_GradingRuleId_Component_Sequence",
                table: "DefaultPlanItems",
                columns: new[] { "GradingRuleId", "Component", "Sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri alma: Vize/Final ağırlıkları varsayılan plandan geri yazılır (diğer bileşenler ve derse özel planlar kaybolur)
            migrationBuilder.AddColumn<int>(
                name: "FinalPercent",
                table: "GradingRules",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MidtermPercent",
                table: "GradingRules",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                "UPDATE GradingRules SET " +
                "MidtermPercent = COALESCE((SELECT WeightPercent FROM DefaultPlanItems p WHERE p.GradingRuleId = GradingRules.Id AND p.Component = 'Vize' AND p.Sequence = 1), 0), " +
                "FinalPercent = COALESCE((SELECT WeightPercent FROM DefaultPlanItems p WHERE p.GradingRuleId = GradingRules.Id AND p.Component = 'Final'), 0);");

            migrationBuilder.DropTable(
                name: "CoursePlanItems");

            migrationBuilder.DropTable(
                name: "DefaultPlanItems");

            migrationBuilder.DropIndex(
                name: "IX_Exams_CourseId_ExamType_Sequence",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "Sequence",
                table: "Exams");

            migrationBuilder.CreateIndex(
                name: "IX_Exams_CourseId_ExamType",
                table: "Exams",
                columns: new[] { "CourseId", "ExamType" },
                unique: true);
        }
    }
}
