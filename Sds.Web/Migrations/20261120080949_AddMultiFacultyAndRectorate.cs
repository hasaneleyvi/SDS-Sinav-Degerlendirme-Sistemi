using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiFacultyAndRectorate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OptikTemplates_Name",
                table: "OptikTemplates");

            migrationBuilder.DropIndex(
                name: "IX_GradingRules_AcademicTermId",
                table: "GradingRules");

            migrationBuilder.AddColumn<int>(
                name: "FacultyId",
                table: "OptikTemplates",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FacultyId",
                table: "GradingRules",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeanUserId",
                table: "Faculties",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FacultyId",
                table: "AuditLogs",
                type: "INTEGER",
                nullable: true);

            // Görev 36 — mevcut veriler tek fakülteye (ilk fakülte = Teknoloji Fakültesi) aittir:
            // notlandırma kuralları ve optik şablonları o fakülteye bağlanır (değerleri değişmez);
            // ilk aktif Dekanlık hesabı o fakültenin Dekanlığına atanır (diğer Dekanlık hesapları Rektörlük atayana kadar yetkisiz kalır);
            // işlem kayıtlarının fakültesi: bölümün fakültesi, bölümsüz kayıtlarda ilk fakülte.
            migrationBuilder.Sql("UPDATE GradingRules SET FacultyId = (SELECT MIN(Id) FROM Faculties);");
            migrationBuilder.Sql("UPDATE OptikTemplates SET FacultyId = (SELECT MIN(Id) FROM Faculties);");
            migrationBuilder.Sql(
                "UPDATE Faculties SET DeanUserId = (SELECT MIN(Id) FROM Users WHERE Role = 'Admin' AND IsActive = 1) " +
                "WHERE Id = (SELECT MIN(Id) FROM Faculties);");
            migrationBuilder.Sql(
                "UPDATE AuditLogs SET FacultyId = COALESCE((SELECT d.FacultyId FROM Departments d WHERE d.Id = AuditLogs.DepartmentId), " +
                "(SELECT MIN(Id) FROM Faculties));");

            migrationBuilder.CreateIndex(
                name: "IX_OptikTemplates_FacultyId_Name",
                table: "OptikTemplates",
                columns: new[] { "FacultyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradingRules_AcademicTermId_FacultyId",
                table: "GradingRules",
                columns: new[] { "AcademicTermId", "FacultyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradingRules_FacultyId",
                table: "GradingRules",
                column: "FacultyId");

            migrationBuilder.CreateIndex(
                name: "IX_Faculties_DeanUserId",
                table: "Faculties",
                column: "DeanUserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_FacultyId",
                table: "AuditLogs",
                column: "FacultyId");

            migrationBuilder.AddForeignKey(
                name: "FK_Faculties_Users_DeanUserId",
                table: "Faculties",
                column: "DeanUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GradingRules_Faculties_FacultyId",
                table: "GradingRules",
                column: "FacultyId",
                principalTable: "Faculties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OptikTemplates_Faculties_FacultyId",
                table: "OptikTemplates",
                column: "FacultyId",
                principalTable: "Faculties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Faculties_Users_DeanUserId",
                table: "Faculties");

            migrationBuilder.DropForeignKey(
                name: "FK_GradingRules_Faculties_FacultyId",
                table: "GradingRules");

            migrationBuilder.DropForeignKey(
                name: "FK_OptikTemplates_Faculties_FacultyId",
                table: "OptikTemplates");

            migrationBuilder.DropIndex(
                name: "IX_OptikTemplates_FacultyId_Name",
                table: "OptikTemplates");

            migrationBuilder.DropIndex(
                name: "IX_GradingRules_AcademicTermId_FacultyId",
                table: "GradingRules");

            migrationBuilder.DropIndex(
                name: "IX_GradingRules_FacultyId",
                table: "GradingRules");

            migrationBuilder.DropIndex(
                name: "IX_Faculties_DeanUserId",
                table: "Faculties");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_FacultyId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "FacultyId",
                table: "OptikTemplates");

            migrationBuilder.DropColumn(
                name: "FacultyId",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "DeanUserId",
                table: "Faculties");

            migrationBuilder.DropColumn(
                name: "FacultyId",
                table: "AuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_OptikTemplates_Name",
                table: "OptikTemplates",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradingRules_AcademicTermId",
                table: "GradingRules",
                column: "AcademicTermId",
                unique: true);
        }
    }
}
