using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddFacultyOptikFormAndClassListLayout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BookletStart",
                table: "OptikFormSettings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KeyLineStudentNo",
                table: "OptikFormSettings",
                type: "TEXT",
                maxLength: 50,
                nullable: false,
                defaultValue: "000000000");

            migrationBuilder.AddColumn<bool>(
                name: "NoExamTypeField",
                table: "OptikFormSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ClassListHeaders",
                table: "Exams",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClassListSheetName",
                table: "Exams",
                type: "TEXT",
                maxLength: 31,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BookletStart",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "KeyLineStudentNo",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "NoExamTypeField",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "ClassListHeaders",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "ClassListSheetName",
                table: "Exams");
        }
    }
}
