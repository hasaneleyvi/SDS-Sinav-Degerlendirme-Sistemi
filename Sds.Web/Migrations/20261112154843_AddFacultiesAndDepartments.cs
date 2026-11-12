using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddFacultiesAndDepartments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "Users",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "Courses",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "Faculties",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Faculties", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    FacultyId = table.Column<int>(type: "INTEGER", nullable: false),
                    HeadUserId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Departments_Faculties_FacultyId",
                        column: x => x.FacultyId,
                        principalTable: "Faculties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Departments_Users_HeadUserId",
                        column: x => x.HeadUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Mevcut veri (sadece kullanıcı veya ders varsa): tek fakülte + "Bilgisayar Mühendisliği" bölümü.
            // Tüm dersler ve Admin dışındaki tüm kullanıcılar bu bölüme atanır. İlk bölüm başkanı başkan olur;
            // "bir bölümün tek başkanı" kuralı için diğer bölüm başkanları Öğretim Üyesi'ne döner.
            // Boş (yeni) veritabanında hiçbir şey eklenmez; demo verisini SeedData oluşturur.
            migrationBuilder.Sql("""
                INSERT INTO Faculties (Name)
                SELECT 'Teknoloji Fakültesi'
                WHERE EXISTS (SELECT 1 FROM Users) OR EXISTS (SELECT 1 FROM Courses);
                """);
            migrationBuilder.Sql("""
                INSERT INTO Departments (Name, Code, FacultyId, HeadUserId)
                SELECT 'Bilgisayar Mühendisliği', 'BM', f.Id,
                       (SELECT u.Id FROM Users u WHERE u.Role = 'BolumBaskani' ORDER BY u.Id LIMIT 1)
                FROM Faculties f;
                """);
            migrationBuilder.Sql("""
                UPDATE Users SET Role = 'OgretimUyesi'
                WHERE Role = 'BolumBaskani'
                  AND Id NOT IN (SELECT HeadUserId FROM Departments WHERE HeadUserId IS NOT NULL);
                """);
            migrationBuilder.Sql("""
                UPDATE Users SET DepartmentId = (SELECT MIN(Id) FROM Departments)
                WHERE Role <> 'Admin' AND EXISTS (SELECT 1 FROM Departments);
                """);
            migrationBuilder.Sql("""
                UPDATE Courses SET DepartmentId = (SELECT MIN(Id) FROM Departments)
                WHERE EXISTS (SELECT 1 FROM Departments);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Users_DepartmentId",
                table: "Users",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_DepartmentId",
                table: "Courses",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_FacultyId_Code",
                table: "Departments",
                columns: new[] { "FacultyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_FacultyId_Name",
                table: "Departments",
                columns: new[] { "FacultyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_HeadUserId",
                table: "Departments",
                column: "HeadUserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Faculties_Name",
                table: "Faculties",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Courses_Departments_DepartmentId",
                table: "Courses",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Departments_DepartmentId",
                table: "Users",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Courses_Departments_DepartmentId",
                table: "Courses");

            migrationBuilder.DropForeignKey(
                name: "FK_Users_Departments_DepartmentId",
                table: "Users");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.DropTable(
                name: "Faculties");

            migrationBuilder.DropIndex(
                name: "IX_Users_DepartmentId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Courses_DepartmentId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Courses");
        }
    }
}
