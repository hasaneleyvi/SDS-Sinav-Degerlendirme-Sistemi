using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddOutcomeVersioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "LearningOutcomes",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "RetiredAt",
                table: "LearningOutcomes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "LearningOutcomes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            // Mevcut çıktılar: sürüm 1, geçerli (RetiredAt boş), oluşturulma zamanı = migration anı (UTC)
            migrationBuilder.Sql("UPDATE LearningOutcomes SET CreatedAt = strftime('%Y-%m-%d %H:%M:%S', 'now');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "RetiredAt",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "LearningOutcomes");
        }
    }
}
