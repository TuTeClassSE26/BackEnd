using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "Attendance" WHERE "Status" NOT IN ('Present', 'Absent')) THEN
                        RAISE EXCEPTION 'Attendance contains unsupported legacy statuses; review the data before migrating.';
                    END IF;
                END $$;
                """);
            migrationBuilder.AddColumn<DateTime>(
                name: "AttendanceOpenedAt",
                table: "Lessons",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AttendanceSavedAt",
                table: "Lessons",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AttendanceSavedByUserId",
                table: "Lessons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AttendanceVersion",
                table: "Lessons",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AttendanceChanges",
                columns: table => new
                {
                    AttendanceChangeId = table.Column<Guid>(type: "uuid", nullable: false),
                    LessonId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ToStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceChanges", x => x.AttendanceChangeId);
                    table.ForeignKey(
                        name: "FK_AttendanceChanges_Lessons_LessonId",
                        column: x => x.LessonId,
                        principalTable: "Lessons",
                        principalColumn: "LessonId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LessonAttendanceStudents",
                columns: table => new
                {
                    LessonId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LessonAttendanceStudents", x => new { x.LessonId, x.StudentId });
                    table.ForeignKey(
                        name: "FK_LessonAttendanceStudents_Lessons_LessonId",
                        column: x => x.LessonId,
                        principalTable: "Lessons",
                        principalColumn: "LessonId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LessonAttendanceStudents_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalTable: "StudentProfiles",
                        principalColumn: "StudentId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswerAnnotations_AttachmentId",
                table: "AttemptAnswerAnnotations",
                column: "AttachmentId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceChanges_LessonId_Version",
                table: "AttendanceChanges",
                columns: new[] { "LessonId", "Version" });

            migrationBuilder.CreateIndex(
                name: "IX_LessonAttendanceStudents_StudentId",
                table: "LessonAttendanceStudents",
                column: "StudentId");

            // Preserve only evidence actually present in legacy attendance; do not invent a full historical roster.
            migrationBuilder.Sql("""
                INSERT INTO "LessonAttendanceStudents" ("LessonId", "StudentId")
                SELECT DISTINCT "LessonId", "StudentId" FROM "Attendance" WHERE NOT "IsDeleted";
                UPDATE "Lessons" l SET
                    "AttendanceOpenedAt" = a.first_seen,
                    "AttendanceSavedAt" = a.last_seen,
                    "AttendanceVersion" = 1
                FROM (
                    SELECT "LessonId", min(COALESCE("CheckedAt", "CreatedAt")) first_seen,
                        max(COALESCE("CheckedAt", "UpdatedAt", "CreatedAt")) last_seen
                    FROM "Attendance" WHERE NOT "IsDeleted" GROUP BY "LessonId"
                ) a WHERE l."LessonId" = a."LessonId";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceChanges");

            migrationBuilder.DropTable(
                name: "LessonAttendanceStudents");

            migrationBuilder.DropIndex(
                name: "IX_AttemptAnswerAnnotations_AttachmentId",
                table: "AttemptAnswerAnnotations");

            migrationBuilder.DropColumn(
                name: "AttendanceOpenedAt",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "AttendanceSavedAt",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "AttendanceSavedByUserId",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "AttendanceVersion",
                table: "Lessons");
        }
    }
}
