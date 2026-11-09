using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddCancelledQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CancelMethod",
                table: "Exams",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "AnswerKeyItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelMethod",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "AnswerKeyItems");
        }
    }
}
