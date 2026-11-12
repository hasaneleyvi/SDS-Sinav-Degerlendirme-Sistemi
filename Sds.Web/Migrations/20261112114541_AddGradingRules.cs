using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddGradingRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GradingRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AcademicTermId = table.Column<int>(type: "INTEGER", nullable: false),
                    MidtermPercent = table.Column<int>(type: "INTEGER", nullable: false),
                    FinalPercent = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradingRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradingRules_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LetterGradeThresholds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GradingRuleId = table.Column<int>(type: "INTEGER", nullable: false),
                    Letter = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false),
                    MinScore = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LetterGradeThresholds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LetterGradeThresholds_GradingRules_GradingRuleId",
                        column: x => x.GradingRuleId,
                        principalTable: "GradingRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GradingRules_AcademicTermId",
                table: "GradingRules",
                column: "AcademicTermId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LetterGradeThresholds_GradingRuleId_Letter",
                table: "LetterGradeThresholds",
                columns: new[] { "GradingRuleId", "Letter" },
                unique: true);

            // Mevcut dönemler için varsayılan kural: Vize %40, Final %60 ve harf alt sınırları
            // (değerler GradeRules.Default ile aynı)
            migrationBuilder.Sql(
                "INSERT INTO GradingRules (AcademicTermId, MidtermPercent, FinalPercent) " +
                "SELECT Id, 40, 60 FROM AcademicTerms;");
            migrationBuilder.Sql(
                "INSERT INTO LetterGradeThresholds (GradingRuleId, Letter, MinScore) " +
                "SELECT r.Id, l.Letter, l.MinScore FROM GradingRules r CROSS JOIN (" +
                "SELECT 'AA' AS Letter, 88 AS MinScore UNION ALL SELECT 'BA', 80 UNION ALL SELECT 'BB', 73 " +
                "UNION ALL SELECT 'CB', 66 UNION ALL SELECT 'CC', 60 UNION ALL SELECT 'DC', 50 " +
                "UNION ALL SELECT 'FF', 0) l;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LetterGradeThresholds");

            migrationBuilder.DropTable(
                name: "GradingRules");
        }
    }
}
