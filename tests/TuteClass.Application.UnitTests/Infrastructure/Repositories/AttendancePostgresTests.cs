using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.UnitTests.Services.Schedules;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class AttendancePostgresFactAttribute : FactAttribute
{
    public AttendancePostgresFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ATTENDANCE_TEST_POSTGRES")))
            Skip = "Set ATTENDANCE_TEST_POSTGRES to a local disposable PostgreSQL server (database creation required).";
    }
}

public class AttendancePostgresTests
{
    [AttendancePostgresFact]
    public async Task Migration_persistence_concurrency_rollback_and_historical_access()
    {
        var adminString = Environment.GetEnvironmentVariable("ATTENDANCE_TEST_POSTGRES")!;
        var database = "attendance_test_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString);
        await admin.OpenAsync();
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin))
            await command.ExecuteNonQueryAsync();
        var cs = new NpgsqlConnectionStringBuilder(adminString) { Database = database, Pooling = false }.ConnectionString;
        ApplicationDbContext Db() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(cs).Options);
        var now = new DateTime(2026, 9, 27, 10, 30, 0, DateTimeKind.Utc);
        var teacher = new User { FullName = "Teacher", Email = "teacher@test.local", Role = new Role { RoleId = 9001, RoleName = "Teacher" },
            TeacherProfile = new TeacherProfile() };
        var student = new User { FullName = "Student", Email = "student@test.local", Role = new Role { RoleId = 9002, RoleName = "Student" },
            StudentProfile = new StudentProfile() };
        var session = new ClassSession {
            StartDateTime = now.AddMinutes(-30), EndDateTime = now.AddMinutes(30),
            Class = new ClassEntity { Teacher = teacher.TeacherProfile, ClassName = "Attendance", NormalizedClassName = "ATTENDANCE",
                Subject = new Subject { SubjectName = "Math", NormalizedName = "MATH" } },
            Lesson = null
        };
        var clock = new Mock<IDateTime>(); clock.SetupGet(x => x.UtcNow).Returns(now);
        ICurrentUser Current(Guid id) {
            var mock = new Mock<ICurrentUser>();
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.UserId).Returns(id);
            return mock.Object;
        }
        ScheduleService Service(ApplicationDbContext db, Guid userId) =>
            AttendanceScheduleServiceFactory.Create(new ScheduleRepository(db), new UserRepository(db), Current(userId), clock.Object, db);
        SaveAttendanceInput Input(AttendanceSheetDto sheet, string status) =>
            new(sheet.Version, sheet.RosterToken, sheet.Students.Select(s => new SaveAttendanceStudent(s.StudentId, status)).ToList());
        try
        {
            await using (var db = Db())
            {
                var previousMigration = db.Database.GetMigrations()
                    .TakeWhile(x => !x.EndsWith("_AddSessionAttendance")).Last();
                await db.GetService<IMigrator>().MigrateAsync(previousMigration);
                teacher.Role = await db.Roles.SingleAsync(r => r.RoleName == "Teacher");
                student.Role = await db.Roles.SingleAsync(r => r.RoleName == "Student");
                db.Users.AddRange(teacher, student);
                db.ClassSessions.Add(session);
                db.ClassStudents.Add(new ClassStudent { Class = session.Class, Student = student.StudentProfile!, Status = "Active", JoinedAt = now.AddDays(-1) });
                await db.SaveChangesAsync();
                var legacy = new ClassSession {
                    ClassId = session.ClassId, StartDateTime = now.AddDays(-2), EndDateTime = now.AddDays(-2).AddHours(1)
                };
                db.ClassSessions.Add(legacy);
                await db.SaveChangesAsync();
                var legacyLessonId = Guid.NewGuid();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "Lessons" ("LessonId", "SessionId", "Title", "CreatedAt", "IsDeleted")
                    VALUES ({legacyLessonId}, {legacy.SessionId}, 'Legacy', {legacy.StartDateTime}, false)
                    """);
                db.Attendances.Add(new() {
                    LessonId = legacyLessonId, StudentId = student.StudentProfile!.StudentId,
                    Status = "Absent", CheckedAt = legacy.StartDateTime
                });
                await db.SaveChangesAsync();
                await db.Database.MigrateAsync();
                (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
                var preserved = await db.Lessons.AsNoTracking().SingleAsync(l => l.LessonId == legacyLessonId);
                preserved.AttendanceOpenedAt.Should().Be(legacy.StartDateTime);
                preserved.AttendanceSavedByUserId.Should().BeNull();
                (await db.Set<LessonAttendanceStudent>().CountAsync(r => r.LessonId == legacyLessonId)).Should().Be(1);
            }
            AttendanceSheetDto first;
            await using (var db = Db())
            {
                first = await Service(db, teacher.UserId).GetAttendanceAsync(session.SessionId, default);
                first.Students.Single().Status.Should().BeNull();
                first.HasOpened.Should().BeFalse();
            }
            await using (var db = Db())
            {
                var result = await Service(db, teacher.UserId).SaveAttendanceAsync(session.SessionId, Input(first, "Present"), default);
                result.Version.Should().Be(1);
            }
            AttendanceSheetDto opened;
            await using (var db = Db())
            {
                opened = await Service(db, teacher.UserId).GetAttendanceAsync(session.SessionId, default);
                opened.Students.Single().Status.Should().Be("Present");
                (await db.Set<AttendanceChange>().CountAsync()).Should().Be(1);
                (await db.Set<LessonAttendanceStudent>().CountAsync()).Should().Be(2);
            }
            async Task<bool> Compete()
            {
                await using var db = Db();
                try { await Service(db, teacher.UserId).SaveAttendanceAsync(session.SessionId, Input(opened, "Absent"), default); return true; }
                catch (ConflictException ex) when (ex.Code == "Attendance.VersionConflict") { return false; }
            }
            var results = await Task.WhenAll(Compete(), Compete());
            results.Count(x => x).Should().Be(1);
            await using (var db = Db())
            {
                var after = await Service(db, teacher.UserId).GetAttendanceAsync(session.SessionId, default);
                after.Version.Should().Be(2);
                after.Students.Single().Status.Should().Be("Absent");
                (await db.Set<AttendanceChange>().CountAsync()).Should().Be(2);
                // Fail the audit insert to prove the entire save, including version and result, rolls back.
                await db.Database.ExecuteSqlRawAsync("""
                    CREATE FUNCTION fail_attendance_audit() RETURNS trigger LANGUAGE plpgsql AS $$
                    BEGIN RAISE EXCEPTION 'test rollback'; END $$;
                    CREATE TRIGGER fail_attendance_audit BEFORE INSERT ON "AttendanceChanges"
                    FOR EACH ROW EXECUTE FUNCTION fail_attendance_audit();
                    """);
            }
            await using (var db = Db())
                await FluentActions.Invoking(() => Service(db, teacher.UserId).SaveAttendanceAsync(session.SessionId,
                    Input(opened with { Version = 2 }, "Present"), default)).Should().ThrowAsync<DbUpdateException>();
            await using (var db = Db())
            {
                var after = await Service(db, teacher.UserId).GetAttendanceAsync(session.SessionId, default);
                after.Version.Should().Be(2);
                after.Students.Single().Status.Should().Be("Absent");
                (await db.Set<AttendanceChange>().CountAsync()).Should().Be(2);
                await FluentActions.Invoking(() => db.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "ClassSessions" SET "StartDateTime" = {now} WHERE "SessionId" = {session.SessionId}"""))
                    .Should().ThrowAsync<PostgresException>().Where(e => e.ConstraintName == "CK_Session_AttendanceLocked");
                await FluentActions.Invoking(() => db.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Attendance" SET "Status" = 'Invalid' WHERE "StudentId" = {student.StudentProfile!.StudentId}"""))
                    .Should().ThrowAsync<PostgresException>().Where(e => e.ConstraintName == "CK_Attendance_Status");
                var enrollment = await db.ClassStudents.SingleAsync();
                enrollment.Status = "Left";
                enrollment.UpdatedAt = now;
                await db.SaveChangesAsync();
            }
            await using (var db = Db())
            {
                var mine = await Service(db, student.UserId).GetMyAttendanceAsync(session.SessionId, default);
                mine.Status.Should().Be("Absent");
                var schedules = new ScheduleRepository(db, Current(student.UserId));
                (await schedules.GetUserAccessibleClassesAsync(student.UserId)).Should().ContainSingle();
                (await schedules.GetSessionsForCalendarAsync([session.ClassId], now.AddHours(-1), now.AddHours(1))).Should().ContainSingle();
                (await schedules.HasAttendanceAccessAsync(session.SessionId, student.StudentProfile!.StudentId, default)).Should().BeTrue();
            }

            await using (var db = Db())
                await db.Database.ExecuteSqlRawAsync("""
                    DROP TRIGGER fail_attendance_audit ON "AttendanceChanges";
                    DROP FUNCTION fail_attendance_audit();
                    """);

            var missedSession = new ClassSession {
                ClassId = session.ClassId,
                StartDateTime = now.AddHours(-2), EndDateTime = now.AddHours(-1)
            };
            await using (var db = Db())
            {
                db.ClassSessions.Add(missedSession);
                await db.SaveChangesAsync();
            }
            await using (var db = Db())
                (await Service(db, teacher.UserId).SaveDefaultAttendanceForCompletedSessionsAsync()).Should().Be(1);
            await using (var db = Db())
            {
                var generated = await Service(db, teacher.UserId).GetAttendanceAsync(missedSession.SessionId, default);
                generated.HasOpened.Should().BeTrue();
                generated.Students.Single().Status.Should().Be("Present");
                generated.CanEdit.Should().BeTrue();
                generated.SavedAt.Should().NotBeNull();
                var generatedLesson = await db.Lessons.SingleAsync(l => l.SessionId == missedSession.SessionId);
                generatedLesson.AttendanceSavedByUserId.Should().BeNull();
                (await db.Set<AttendanceChange>().SingleAsync(x => x.LessonId == generatedLesson.LessonId))
                    .ChangedByUserId.Should().Be(Guid.Empty);
            }
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
