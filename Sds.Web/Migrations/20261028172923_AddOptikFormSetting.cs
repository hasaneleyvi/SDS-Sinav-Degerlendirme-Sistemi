using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddOptikFormSetting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OptikFormSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    StudentNoStart = table.Column<int>(type: "INTEGER", nullable: false),
                    StudentNoLength = table.Column<int>(type: "INTEGER", nullable: false),
                    ExamTypeStart = table.Column<int>(type: "INTEGER", nullable: false),
                    NameStart = table.Column<int>(type: "INTEGER", nullable: false),
                    NameLength = table.Column<int>(type: "INTEGER", nullable: false),
                    AnswersStart = table.Column<int>(type: "INTEGER", nullable: false),
                    AnswersLength = table.Column<int>(type: "INTEGER", nullable: false),
                    BookletInFirstChar = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptikFormSettings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OptikFormSettings");
        }
    }
}
