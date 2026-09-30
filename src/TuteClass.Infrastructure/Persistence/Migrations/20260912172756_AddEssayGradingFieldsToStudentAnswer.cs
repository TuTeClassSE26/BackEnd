using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEssayGradingFieldsToStudentAnswer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AiFeedbackJson",
                table: "StudentAnswers",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AiSuggestedScore",
                table: "StudentAnswers",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GradedBy",
                table: "StudentAnswers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GradingStatus",
                table: "StudentAnswers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "UNGRADED");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiFeedbackJson",
                table: "StudentAnswers");

            migrationBuilder.DropColumn(
                name: "AiSuggestedScore",
                table: "StudentAnswers");

            migrationBuilder.DropColumn(
                name: "GradedBy",
                table: "StudentAnswers");

            migrationBuilder.DropColumn(
                name: "GradingStatus",
                table: "StudentAnswers");
        }
    }
}
