using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddExamEvaluationSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AiDraftAt",
                table: "ExamEvaluations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiDraftText",
                table: "ExamEvaluations",
                type: "TEXT",
                maxLength: 8000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiModel",
                table: "ExamEvaluations",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "ExamEvaluations",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "OgretimElemani"); // Görev 43 öncesi değerlendirmeler öğretim elemanının
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiDraftAt",
                table: "ExamEvaluations");

            migrationBuilder.DropColumn(
                name: "AiDraftText",
                table: "ExamEvaluations");

            migrationBuilder.DropColumn(
                name: "AiModel",
                table: "ExamEvaluations");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "ExamEvaluations");
        }
    }
}
