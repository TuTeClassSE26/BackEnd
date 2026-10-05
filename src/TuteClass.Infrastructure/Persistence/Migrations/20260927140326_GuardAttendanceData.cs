using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GuardAttendanceData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The session row lock taken by attendance writes also serializes schedule updates.
            migrationBuilder.Sql("""
                CREATE FUNCTION guard_attendance_schedule() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (NEW."StartDateTime" IS DISTINCT FROM OLD."StartDateTime"
                        OR NEW."EndDateTime" IS DISTINCT FROM OLD."EndDateTime"
                        OR NEW."ClassId" IS DISTINCT FROM OLD."ClassId"
                        OR (NEW."IsDeleted" AND NOT OLD."IsDeleted")
                        OR (NEW."Status" = 'Cancelled' AND OLD."Status" <> 'Cancelled'))
                        AND EXISTS (SELECT 1 FROM "Lessons" WHERE "SessionId" = OLD."SessionId"
                            AND "AttendanceOpenedAt" IS NOT NULL)
                    THEN
                        RAISE EXCEPTION 'Session has attendance' USING ERRCODE = '23514',
                            CONSTRAINT = 'CK_Session_AttendanceLocked';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER attendance_schedule_guard BEFORE UPDATE ON "ClassSessions"
                FOR EACH ROW EXECUTE FUNCTION guard_attendance_schedule();
                """);
            migrationBuilder.AddCheckConstraint(
                name: "CK_Attendance_Status",
                table: "Attendance",
                sql: "\"Status\" IN ('Present', 'Absent')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS attendance_schedule_guard ON "ClassSessions";
                DROP FUNCTION IF EXISTS guard_attendance_schedule();
                """);
            migrationBuilder.DropCheckConstraint(
                name: "CK_Attendance_Status",
                table: "Attendance");
        }
    }
}
