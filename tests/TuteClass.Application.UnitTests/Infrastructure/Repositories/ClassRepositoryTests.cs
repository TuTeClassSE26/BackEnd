using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class ClassRepositoryTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task GetAttendanceFacts_UsesEndedSessionsAndPresentRowsForRequestedStudents()
    {
        await using var db = CreateDbContext();
        var now = new DateTime(2026, 9, 28, 12, 0, 0, DateTimeKind.Utc);
        var classId = Guid.NewGuid();
        var activeId = Guid.NewGuid();
        var leftId = Guid.NewGuid();
        var lateId = Guid.NewGuid();
        var otherClassId = Guid.NewGuid();
        ClassSession Session(Guid id, int startHoursAgo, string status = "Scheduled", Guid? owner = null) =>
            new() { SessionId = id, ClassId = owner ?? classId, Status = status,
                StartDateTime = now.AddHours(-startHoursAgo), EndDateTime = now.AddHours(1 - startHoursAgo) };
        var first = Session(Guid.NewGuid(), 5);
        var second = Session(Guid.NewGuid(), 3);
        var future = Session(Guid.NewGuid(), -1);
        var cancelled = Session(Guid.NewGuid(), 6, "Cancelled");
        var other = Session(Guid.NewGuid(), 5, owner: otherClassId);
        var firstLesson = new Lesson { Session = first, SessionId = first.SessionId };
        var secondLesson = new Lesson { Session = second, SessionId = second.SessionId };
        var futureLesson = new Lesson { Session = future, SessionId = future.SessionId };
        var cancelledLesson = new Lesson { Session = cancelled, SessionId = cancelled.SessionId };
        var otherLesson = new Lesson { Session = other, SessionId = other.SessionId };
        db.ClassSessions.AddRange(first, second, future, cancelled, other);
        db.Attendances.AddRange(
            new Attendance { Lesson = firstLesson, StudentId = activeId, Status = "Present" },
            new Attendance { Lesson = firstLesson, StudentId = leftId, Status = "Present" },
            new Attendance { Lesson = firstLesson, StudentId = lateId, Status = "Present" },
            new Attendance { Lesson = secondLesson, StudentId = leftId, Status = "Present" },
            new Attendance { Lesson = secondLesson, StudentId = lateId, Status = "Absent" },
            new Attendance { Lesson = futureLesson, StudentId = activeId, Status = "Present" },
            new Attendance { Lesson = cancelledLesson, StudentId = activeId, Status = "Present" },
            new Attendance { Lesson = otherLesson, StudentId = activeId, Status = "Present" });
        await db.SaveChangesAsync();

        var result = await new ClassRepository(db).GetAttendanceFactsAsync(
            classId, [activeId, leftId, lateId], now);

        result.Sessions.Select(session => session.SessionId).Should().BeEquivalentTo([first.SessionId, second.SessionId]);
        result.PresentPairs.Select(pair => (pair.StudentId, pair.SessionId)).Should().BeEquivalentTo(
            [(activeId, first.SessionId), (leftId, first.SessionId), (leftId, second.SessionId),
             (lateId, first.SessionId)]);
    }

    [Fact]
    public async Task GetStudentSessionAttendance_ReturningStudent_HidesUnrecordedSessionsFromTimeAway()
    {
        await using var db = CreateDbContext();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var day = new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc);
        ClassSession Session(int dayOffset) => new() { SessionId = Guid.NewGuid(), ClassId = classId,
            Status = "Scheduled", StartDateTime = day.AddDays(dayOffset), EndDateTime = day.AddDays(dayOffset).AddHours(1) };
        var before = Session(0);
        var away = Session(1);
        var after = Session(3);
        db.ClassSessions.AddRange(before, away, after);
        db.Attendances.Add(new Attendance { Lesson = new Lesson { Session = before, SessionId = before.SessionId },
            StudentId = studentId, Status = "Present" });
        db.Set<ClassStudent>().Add(new ClassStudent { ClassId = classId, StudentId = studentId, Status = "Active",
            JoinedAt = day.AddDays(-1), TuitionStartDate = new DateOnly(2026, 9, 22) });
        await db.SaveChangesAsync();

        var result = await new ClassRepository(db).GetStudentSessionAttendanceAsync(classId, studentId);

        result.Select(session => session.SessionId).Should().BeEquivalentTo([before.SessionId, after.SessionId]);
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StatusNull_ReturnsAllActiveAndCompleted_ExcludesSoftDeleted()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();

        var activeClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Active Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-2),
            IsDeleted = false
        };

        var completedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Completed Class",
            Status = ClassStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-1),
            IsDeleted = false
        };

        var deletedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Deleted Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = true
        };

        var otherTeacherClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = otherTeacherId,
            ClassName = "Other Teacher Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };

        db.Classes.AddRange(activeClass, completedClass, deletedClass, otherTeacherClass);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: null);

        result.Should().HaveCount(2);
        result[0].ClassName.Should().Be("Completed Class");
        result[0].Status.Should().Be("Completed");
        result[1].ClassName.Should().Be("Active Class");
        result[1].Status.Should().Be("Active");
        result.Select(x => x.ClassName).Should().NotContain("Deleted Class");
        result.Select(x => x.ClassName).Should().NotContain("Other Teacher Class");
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StatusActive_ReturnsActiveClassesOnly()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();

        var activeClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Active Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-1),
            IsDeleted = false
        };

        var completedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Completed Class",
            Status = ClassStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };

        db.Classes.AddRange(activeClass, completedClass);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: "Active");

        result.Should().HaveCount(1);
        result[0].ClassName.Should().Be("Active Class");
        result[0].Status.Should().Be("Active");
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StatusCompleted_ReturnsCompletedClassesOnly()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();

        var activeClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Active Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-1),
            IsDeleted = false
        };

        var completedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Completed Class",
            Status = ClassStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };

        db.Classes.AddRange(activeClass, completedClass);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: "Completed");

        result.Should().HaveCount(1);
        result[0].ClassName.Should().Be("Completed Class");
        result[0].Status.Should().Be("Completed");
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StudentCountsAndPendingCountsAreAccurate()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            ClassName = "Math 101",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            ClassStudents = new List<ClassStudent>
            {
                new() { StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Active.ToString() },
                new() { StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Active.ToString() },
                new() { StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Pending.ToString() },
                new() { StudentId = Guid.NewGuid(), Status = "Dropped" }
            }
        };

        db.Classes.Add(classEntity);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: null);

        result.Should().HaveCount(1);
        result[0].StudentCount.Should().Be(2);
        result[0].PendingApprovalCount.Should().Be(1);
    }

    [Fact]
    public async Task DeactivateExpiredInvitationsAsync_OnlyDeactivatesActiveExpiredInvitations()
    {
        await using var db = CreateDbContext();
        var now = new DateTime(2026, 8, 14, 12, 0, 0, DateTimeKind.Utc);

        var expired = CreateInvitation("INV00001", now.AddMinutes(-1), isActive: true);
        var expiresNow = CreateInvitation("INV00002", now, isActive: true);
        var future = CreateInvitation("INV00003", now.AddMinutes(1), isActive: true);
        var noExpiry = CreateInvitation("INV00004", null, isActive: true);
        var alreadyInactive = CreateInvitation("INV00005", now.AddMinutes(-1), isActive: false);

        db.ClassInvitations.AddRange(expired, expiresNow, future, noExpiry, alreadyInactive);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var deactivatedCount = await repository.DeactivateExpiredInvitationsAsync(now);
        await db.SaveChangesAsync();

        deactivatedCount.Should().Be(2);
        expired.IsActive.Should().BeFalse();
        expiresNow.IsActive.Should().BeFalse();
        future.IsActive.Should().BeTrue();
        noExpiry.IsActive.Should().BeTrue();
        alreadyInactive.IsActive.Should().BeFalse();
    }

    private static ClassInvitation CreateInvitation(string inviteCode, DateTime? expiresAt, bool isActive)
    {
        return new ClassInvitation
        {
            InvitationId = Guid.NewGuid(),
            ClassId = Guid.NewGuid(),
            InviteCode = inviteCode,
            InviteToken = Guid.NewGuid().ToString("N"),
            ExpiresAt = expiresAt,
            IsActive = isActive,
            CreatedByUserId = Guid.NewGuid()
        };
    }
}
