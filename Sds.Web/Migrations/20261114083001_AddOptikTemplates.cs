using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddOptikTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "OptikFormSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "OptikTemplateId",
                table: "OptikFormSettings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RetiredAt",
                table: "OptikFormSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "OptikFormSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "OptikFormSettingId",
                table: "Exams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OptikTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptikTemplates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OptikFormSettings_OptikTemplateId_Version",
                table: "OptikFormSettings",
                columns: new[] { "OptikTemplateId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exams_OptikFormSettingId",
                table: "Exams",
                column: "OptikFormSettingId");

            migrationBuilder.CreateIndex(
                name: "IX_OptikTemplates_Name",
                table: "OptikTemplates",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Exams_OptikFormSettings_OptikFormSettingId",
                table: "Exams",
                column: "OptikFormSettingId",
                principalTable: "OptikFormSettings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OptikFormSettings_OptikTemplates_OptikTemplateId",
                table: "OptikFormSettings",
                column: "OptikTemplateId",
                principalTable: "OptikTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Mevcut tek ayar kaydı: oluşturma zamanı bilinmiyor, migration tarihi yazılır. Şablona bağlama ("Standart Form",
            // sürüm 1) ve "Alternatif Form" açılışta SeedData → OptikTemplateStore.EnsureSeedAsync ile yapılır.
            migrationBuilder.Sql("UPDATE \"OptikFormSettings\" SET \"CreatedAt\" = '2026-11-14 00:00:00' WHERE \"CreatedAt\" < '2000-01-01';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Exams_OptikFormSettings_OptikFormSettingId",
                table: "Exams");

            migrationBuilder.DropForeignKey(
                name: "FK_OptikFormSettings_OptikTemplates_OptikTemplateId",
                table: "OptikFormSettings");

            migrationBuilder.DropTable(
                name: "OptikTemplates");

            migrationBuilder.DropIndex(
                name: "IX_OptikFormSettings_OptikTemplateId_Version",
                table: "OptikFormSettings");

            migrationBuilder.DropIndex(
                name: "IX_Exams_OptikFormSettingId",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "OptikTemplateId",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "RetiredAt",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "OptikFormSettings");

            migrationBuilder.DropColumn(
                name: "OptikFormSettingId",
                table: "Exams");
        }
    }
}
