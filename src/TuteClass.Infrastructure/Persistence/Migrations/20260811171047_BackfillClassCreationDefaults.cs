using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillClassCreationDefaults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "Classes"
                SET "GradeLevel" = 'Other'
                WHERE "GradeLevel" = '';

                UPDATE "Classes"
                SET "GradeLevel" = substring("GradeLevel" from 6)
                WHERE "GradeLevel" ~ '^Grade([1-9]|1[0-2])$';
                """);

            migrationBuilder.Sql(
                """
                INSERT INTO "ClassSettings" (
                    "ClassId",
                    "RequireStudentApproval",
                    "AllowStudentLeave",
                    "AllowStudentViewGrades",
                    "AllowFeedActivity")
                SELECT
                    c."ClassId",
                    false,
                    true,
                    false,
                    true
                FROM "Classes" AS c
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM "ClassSettings" AS s
                    WHERE s."ClassId" = c."ClassId");
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE "Classes"
                ALTER COLUMN "GradeLevel" DROP DEFAULT;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE "Classes"
                ALTER COLUMN "GradeLevel" SET DEFAULT '';
                """);
        }
    }
}
