using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddPasswordResetRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PasswordResetRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ProcessedByUserId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordResetRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PasswordResetRequests_Users_ProcessedByUserId",
                        column: x => x.ProcessedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PasswordResetRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetRequests_ProcessedByUserId",
                table: "PasswordResetRequests",
                column: "ProcessedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetRequests_UserId_Status",
                table: "PasswordResetRequests",
                columns: new[] { "UserId", "Status" });

            // Mevcut veritabanındaki demo kullanıcıların sicil numaraları 5 haneli yapılır (SeedData ile aynı)
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '10421' WHERE Email = 'hkaplan@selcuk.edu.tr';");
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '10587' WHERE Email = 'myildirim@selcuk.edu.tr';");
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '11234' WHERE Email = 'saydogan@selcuk.edu.tr';");
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '11869' WHERE Email = 'ekaratas@selcuk.edu.tr';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PasswordResetRequests");

            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '1001' WHERE Email = 'hkaplan@selcuk.edu.tr';");
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '1002' WHERE Email = 'myildirim@selcuk.edu.tr';");
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '1003' WHERE Email = 'saydogan@selcuk.edu.tr';");
            migrationBuilder.Sql("UPDATE Users SET EmployeeNumber = '1004' WHERE Email = 'ekaratas@selcuk.edu.tr';");
        }
    }
}
