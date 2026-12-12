using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddFacultyDeputies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeputyFacultyId",
                table: "Users",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_DeputyFacultyId",
                table: "Users",
                column: "DeputyFacultyId");

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Faculties_DeputyFacultyId",
                table: "Users",
                column: "DeputyFacultyId",
                principalTable: "Faculties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Users_Faculties_DeputyFacultyId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_DeputyFacultyId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DeputyFacultyId",
                table: "Users");
        }
    }
}
