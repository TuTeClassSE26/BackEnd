using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TightenScheduleLessonRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "Comments"
                SET "LessonId" = NULL
                WHERE "LessonId" IN (
                    SELECT "LessonId" FROM "Lessons" WHERE "SessionId" IS NULL);

                UPDATE "LearningMaterials"
                SET "LessonId" = NULL
                WHERE "LessonId" IN (
                    SELECT "LessonId" FROM "Lessons" WHERE "SessionId" IS NULL);

                UPDATE "Assignments"
                SET "LessonId" = NULL
                WHERE "LessonId" IN (
                    SELECT "LessonId" FROM "Lessons" WHERE "SessionId" IS NULL);

                DELETE FROM "Attendance"
                WHERE "LessonId" IN (
                    SELECT "LessonId" FROM "Lessons" WHERE "SessionId" IS NULL);

                DELETE FROM "Lessons" WHERE "SessionId" IS NULL;

                UPDATE "Comments"
                SET "LessonId" = NULL
                WHERE "LessonId" IN (
                    SELECT "LessonId"
                    FROM (
                        SELECT "LessonId",
                               ROW_NUMBER() OVER (PARTITION BY "SessionId" ORDER BY "LessonId") AS rn
                        FROM "Lessons"
                        WHERE "SessionId" IS NOT NULL
                    ) ranked
                    WHERE rn > 1);

                UPDATE "LearningMaterials"
                SET "LessonId" = NULL
                WHERE "LessonId" IN (
                    SELECT "LessonId"
                    FROM (
                        SELECT "LessonId",
                               ROW_NUMBER() OVER (PARTITION BY "SessionId" ORDER BY "LessonId") AS rn
                        FROM "Lessons"
                        WHERE "SessionId" IS NOT NULL
                    ) ranked
                    WHERE rn > 1);

                UPDATE "Assignments"
                SET "LessonId" = NULL
                WHERE "LessonId" IN (
                    SELECT "LessonId"
                    FROM (
                        SELECT "LessonId",
                               ROW_NUMBER() OVER (PARTITION BY "SessionId" ORDER BY "LessonId") AS rn
                        FROM "Lessons"
                        WHERE "SessionId" IS NOT NULL
                    ) ranked
                    WHERE rn > 1);

                DELETE FROM "Attendance"
                WHERE "LessonId" IN (
                    SELECT "LessonId"
                    FROM (
                        SELECT "LessonId",
                               ROW_NUMBER() OVER (PARTITION BY "SessionId" ORDER BY "LessonId") AS rn
                        FROM "Lessons"
                        WHERE "SessionId" IS NOT NULL
                    ) ranked
                    WHERE rn > 1);

                DELETE FROM "Lessons"
                WHERE "LessonId" IN (
                    SELECT "LessonId"
                    FROM (
                        SELECT "LessonId",
                               ROW_NUMBER() OVER (PARTITION BY "SessionId" ORDER BY "LessonId") AS rn
                        FROM "Lessons"
                        WHERE "SessionId" IS NOT NULL
                    ) ranked
                    WHERE rn > 1);
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Lessons_Classes_ClassId",
                table: "Lessons");

            migrationBuilder.DropIndex(
                name: "IX_Lessons_ClassId",
                table: "Lessons");

            migrationBuilder.DropIndex(
                name: "IX_Lessons_SessionId",
                table: "Lessons");

            migrationBuilder.DropIndex(
                name: "IX_ClassSessions_ClassId",
                table: "ClassSessions");

            migrationBuilder.DropIndex(
                name: "IX_ClassSessions_PatternId",
                table: "ClassSessions");

            migrationBuilder.DropColumn(
                name: "ClassId",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "LessonDate",
                table: "Lessons");

            migrationBuilder.AlterColumn<Guid>(
                name: "SessionId",
                table: "Lessons",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "ClassSessions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Lessons_SessionId",
                table: "Lessons",
                column: "SessionId",
                unique: true,
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSessions_ClassId_StartDateTime",
                table: "ClassSessions",
                columns: new[] { "ClassId", "StartDateTime" },
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSessions_PatternId",
                table: "ClassSessions",
                column: "PatternId",
                filter: "\"PatternId\" IS NOT NULL AND \"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Lessons_SessionId",
                table: "Lessons");

            migrationBuilder.DropIndex(
                name: "IX_ClassSessions_ClassId_StartDateTime",
                table: "ClassSessions");

            migrationBuilder.DropIndex(
                name: "IX_ClassSessions_PatternId",
                table: "ClassSessions");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "ClassSessions");

            migrationBuilder.AlterColumn<Guid>(
                name: "SessionId",
                table: "Lessons",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "ClassId",
                table: "Lessons",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "LessonDate",
                table: "Lessons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.Sql(
                """
                UPDATE "Lessons" AS l
                SET "ClassId" = s."ClassId",
                    "LessonDate" = s."StartDateTime"
                FROM "ClassSessions" AS s
                WHERE l."SessionId" = s."SessionId";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Lessons_ClassId",
                table: "Lessons",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_Lessons_SessionId",
                table: "Lessons",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSessions_ClassId",
                table: "ClassSessions",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSessions_PatternId",
                table: "ClassSessions",
                column: "PatternId");

            migrationBuilder.AddForeignKey(
                name: "FK_Lessons_Classes_ClassId",
                table: "Lessons",
                column: "ClassId",
                principalTable: "Classes",
                principalColumn: "ClassId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
