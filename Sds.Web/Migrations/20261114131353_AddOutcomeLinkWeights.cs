using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sds.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddOutcomeLinkWeights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Rationale",
                table: "OutcomeQuestions",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "OutcomeQuestions",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Birincil");

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "OutcomeQuestions",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "OgretimElemani");

            migrationBuilder.AddColumn<int>(
                name: "WeightPercent",
                table: "OutcomeQuestions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 100);

            // Mevcut eşleştirmeler (Görev 27): tek çıktılı soru Birincil %100 (varsayılan değerler).
            // Birden fazla çıktılı eski soru: ağırlıklar eşit dağıtılır (3 çıktı → 34/33/33; artan en küçük Id'ye), hepsi İkincil
            // (hangisinin birincil olduğu bilinmiyor; öğretim elemanı Adım 5'te düzenler). Kural: OutcomeWeights.EqualSplit.
            migrationBuilder.Sql("""
                UPDATE OutcomeQuestions
                SET Role = 'Ikincil',
                    WeightPercent = 100 / (SELECT COUNT(*) FROM OutcomeQuestions o
                                           WHERE o.ExamId = OutcomeQuestions.ExamId AND o.QuestionNo = OutcomeQuestions.QuestionNo)
                WHERE (SELECT COUNT(*) FROM OutcomeQuestions o
                       WHERE o.ExamId = OutcomeQuestions.ExamId AND o.QuestionNo = OutcomeQuestions.QuestionNo) > 1;
                """);
            migrationBuilder.Sql("""
                UPDATE OutcomeQuestions
                SET WeightPercent = WeightPercent + (100 - (SELECT SUM(o.WeightPercent) FROM OutcomeQuestions o
                                                            WHERE o.ExamId = OutcomeQuestions.ExamId AND o.QuestionNo = OutcomeQuestions.QuestionNo))
                WHERE Id = (SELECT MIN(o.Id) FROM OutcomeQuestions o
                            WHERE o.ExamId = OutcomeQuestions.ExamId AND o.QuestionNo = OutcomeQuestions.QuestionNo);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Rationale",
                table: "OutcomeQuestions");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "OutcomeQuestions");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "OutcomeQuestions");

            migrationBuilder.DropColumn(
                name: "WeightPercent",
                table: "OutcomeQuestions");
        }
    }
}
