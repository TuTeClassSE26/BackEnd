using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileClassCreationAfterSeederMerge : Migration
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

                ALTER TABLE "Classes"
                ALTER COLUMN "GradeLevel" TYPE character varying(20),
                ALTER COLUMN "GradeLevel" DROP DEFAULT;

                CREATE INDEX IF NOT EXISTS "IX_Classes_GradeLevel"
                ON "Classes" ("GradeLevel")
                WHERE "IsDeleted" = false;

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE "Classes"
                ALTER COLUMN "GradeLevel" TYPE character varying(50),
                ALTER COLUMN "GradeLevel" SET DEFAULT '';
                """);
        }
    }
}
