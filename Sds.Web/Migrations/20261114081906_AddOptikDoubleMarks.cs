using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddOptikDoubleMarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BlankChars",
                table: "OptikFormSettings",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: " -");

            migrationBuilder.AddColumn<string>(
                name: "DoubleMarkChar",
                table: "OptikFormSettings",
                type: "TEXT",
                maxLength: 1,
                nullable: false,
                defaultValue: "*");

            migrationBuilder.AddColumn<int>(
                name: "DoubleCount",
                table: "ExamScores",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "InvalidCount",
                table: "ExamScores",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BlankChars",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "DoubleMarkChar",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "DoubleCount",
                table: "ExamScores");

            migrationBuilder.DropColumn(
                name: "InvalidCount",
                table: "ExamScores");
        }
    }
}
