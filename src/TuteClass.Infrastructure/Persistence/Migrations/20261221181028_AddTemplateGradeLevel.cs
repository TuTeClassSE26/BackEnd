using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTemplateGradeLevel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GradeLevel",
                table: "LearningPathTemplates",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            // Templates saved before this column took the grade of the class they came from.
            migrationBuilder.Sql("""
                UPDATE "LearningPathTemplates" t
                SET "GradeLevel" = c."GradeLevel"
                FROM "LearningPaths" p
                JOIN "Classes" c ON c."ClassId" = p."ClassId"
                WHERE p."LearningPathId" = t."SourceLearningPathId" AND t."GradeLevel" = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GradeLevel",
                table: "LearningPathTemplates");
        }
    }
}
