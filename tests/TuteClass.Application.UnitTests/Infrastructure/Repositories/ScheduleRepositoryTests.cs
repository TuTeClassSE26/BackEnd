using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class ScheduleRepositoryTests
{
    [Fact]
    public void ClassSessionModel_AllowsCancelledStatusAndReason()
    {
        using var db = CreateDbContext();

        var entityType = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(ClassSession));
        entityType.Should().NotBeNull();
        var sessionEntityType = entityType!;
        var constraint = sessionEntityType.GetCheckConstraints()
            .Single(item => item.Name == "CK_ClassSessions_Status");

        constraint.Sql.Should().Be("\"Status\" IN ('Scheduled', 'Completed', 'Cancelled')");
        Enum.GetValues<SessionStatus>().Should().Equal(
            SessionStatus.Scheduled,
            SessionStatus.Completed,
            SessionStatus.Cancelled);
        var cancellationReason = sessionEntityType.FindProperty(nameof(ClassSession.CancellationReason));
        cancellationReason.Should().NotBeNull();
        cancellationReason!.GetMaxLength().Should().Be(500);
    }

    [Fact]
    public async Task GetSessionWithDetailsAsync_IncludesDetailsAndExcludesSoftDeleted()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var visible = CreateSession(classEntity, Utc(1, 0), Utc(2, 30));
        visible.Status = SessionStatus.Cancelled.ToString();
        visible.CancellationReason = "Teacher unavailable";
        visible.Lesson = new Lesson
        {
            LessonId = Guid.NewGuid(),
            SessionId = visible.SessionId,
            Title = "Lesson"
        };
        var deleted = CreateSession(classEntity, Utc(3, 0), Utc(4, 30));
        deleted.IsDeleted = true;
        db.AddRange(classEntity, visible, deleted);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var result = await repository.GetSessionWithDetailsAsync(visible.SessionId, true);
        var deletedResult = await repository.GetSessionWithDetailsAsync(deleted.SessionId, true);

        result.Should().NotBeNull();
        result!.Class.Subject.SubjectName.Should().Be("Math");
        result.Class.Teacher.TeacherId.Should().Be(classEntity.TeacherId);
        result.Class.ClassSettings.Should().NotBeNull();
        result.Lesson.Should().NotBeNull();
        result.Status.Should().Be(SessionStatus.Cancelled.ToString());
        result.CancellationReason.Should().Be("Teacher unavailable");
        deletedResult.Should().BeNull();
    }

    [Fact]
    public async Task HasTeacherOverlapAsync_ExcludesCurrentDeletedAndBoundarySlots()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var current = CreateSession(classEntity, Utc(1, 0), Utc(2, 30));
        var overlap = CreateSession(classEntity, Utc(3, 0), Utc(4, 30));
        overlap.Status = SessionStatus.Cancelled.ToString();
        var deletedByBusinessRule = CreateSession(classEntity, Utc(5, 0), Utc(6, 30));
        deletedByBusinessRule.IsDeleted = true;
        var deleted = CreateSession(classEntity, Utc(7, 0), Utc(8, 30));
        deleted.IsDeleted = true;
        db.AddRange(classEntity, current, overlap, deletedByBusinessRule, deleted);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var overlapsExisting = await repository.HasTeacherOverlapAsync(
            classEntity.TeacherId,
            current.SessionId,
            Utc(3, 30),
            Utc(5, 0));
        var touchesBoundary = await repository.HasTeacherOverlapAsync(
            classEntity.TeacherId,
            current.SessionId,
            Utc(4, 30),
            Utc(5, 0));
        var overlapsDeletedByBusinessRule = await repository.HasTeacherOverlapAsync(
            classEntity.TeacherId,
            current.SessionId,
            Utc(5, 30),
            Utc(6, 0));
        var overlapsDeleted = await repository.HasTeacherOverlapAsync(
            classEntity.TeacherId,
            current.SessionId,
            Utc(7, 30),
            Utc(8, 0));

        overlapsExisting.Should().BeTrue();
        touchesBoundary.Should().BeFalse();
        overlapsDeletedByBusinessRule.Should().BeFalse();
        overlapsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task GetPatternWithClassAsync_IncludesClassAndExcludesSoftDeleted()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var pattern = CreatePattern(classEntity);
        var deleted = CreatePattern(classEntity);
        deleted.IsDeleted = true;
        db.AddRange(classEntity, pattern, deleted);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var result = await repository.GetPatternWithClassAsync(pattern.PatternId);
        var deletedResult = await repository.GetPatternWithClassAsync(deleted.PatternId);

        result.Should().NotBeNull();
        result!.Class.ClassSettings.Should().NotBeNull();
        result.Class.Teacher.TeacherId.Should().Be(classEntity.TeacherId);
        deletedResult.Should().BeNull();
    }

    [Fact]
    public async Task GetSessionsByPatternIdAsync_IncludesLessonCollections()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var pattern = CreatePattern(classEntity);
        var session = CreateSession(classEntity, Utc(1, 0), Utc(2, 30));
        session.PatternId = pattern.PatternId;
        session.Lesson = new Lesson
        {
            LessonId = Guid.NewGuid(),
            SessionId = session.SessionId,
            Title = "Lesson"
        };
        var other = CreateSession(classEntity, Utc(3, 0), Utc(4, 30));
        db.AddRange(classEntity, pattern, session, other);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var result = await repository.GetSessionsByPatternIdAsync(pattern.PatternId);

        result.Should().ContainSingle(item => item.SessionId == session.SessionId);
        result[0].Lesson.Should().NotBeNull();
    }

    [Fact]
    public async Task GetActiveSessionsInClassRangeAsync_ReturnsScheduledAndCompletedInStableOrder()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var later = CreateSession(classEntity, Utc(5, 0), Utc(6, 0));
        var earlier = CreateSession(classEntity, Utc(3, 0), Utc(4, 0));
        earlier.Status = SessionStatus.Completed.ToString();
        var deleted = CreateSession(classEntity, Utc(4, 0), Utc(5, 0));
        deleted.IsDeleted = true;
        db.AddRange(classEntity, later, earlier, deleted);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var result = await repository.GetActiveSessionsInClassRangeAsync(
            classEntity.ClassId,
            Utc(2, 0),
            Utc(6, 0));

        result.Select(session => session.SessionId).Should().Equal(earlier.SessionId, later.SessionId);
    }

    [Fact]
    public async Task GetSessionsForCalendarAsync_ExcludesSoftDeletedSession()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var visible = CreateSession(classEntity, Utc(1, 0), Utc(2, 0));
        visible.Status = SessionStatus.Cancelled.ToString();
        var deleted = CreateSession(classEntity, Utc(3, 0), Utc(4, 0));
        deleted.IsDeleted = true;
        db.AddRange(classEntity, visible, deleted);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var result = await repository.GetSessionsForCalendarAsync(
            [classEntity.ClassId],
            Utc(0, 0),
            Utc(5, 0));

        result.Should().ContainSingle(session =>
            session.SessionId == visible.SessionId &&
            session.Status == SessionStatus.Cancelled.ToString());
    }

    [Fact]
    public async Task HasConflictingSessionAsync_CancelledSessionKeepsItsSlot()
    {
        await using var db = CreateDbContext();
        var classEntity = CreateClass();
        var cancelled = CreateSession(classEntity, Utc(1, 0), Utc(2, 30));
        cancelled.Status = SessionStatus.Cancelled.ToString();
        db.AddRange(classEntity, cancelled);
        await db.SaveChangesAsync();
        var repository = new ScheduleRepository(db);

        var result = await repository.HasConflictingSessionAsync(
            classEntity.ClassId,
            Utc(1, 30),
            Utc(2, 0));

        result.Should().BeTrue();
    }

    private static SchedulePattern CreatePattern(ClassEntity classEntity)
        => new()
        {
            PatternId = Guid.NewGuid(),
            ClassId = classEntity.ClassId,
            Class = classEntity,
            DaysOfWeek = "Monday",
            StartTime = "08:00",
            EndTime = "09:30",
            StartDate = Utc(1, 0).Date,
            RepeatEndType = "Occurrences",
            Occurrences = 4
        };

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static ClassEntity CreateClass()
    {
        var classId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        return new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Math 9A",
            Teacher = new TeacherProfile { TeacherId = teacherId, UserId = Guid.NewGuid() },
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Math" },
            ClassSettings = new ClassSettings
            {
                ClassId = classId,
                SessionDurationMinutes = 90
            }
        };
    }

    private static ClassSession CreateSession(
        ClassEntity classEntity,
        DateTime start,
        DateTime end)
        => new()
        {
            SessionId = Guid.NewGuid(),
            ClassId = classEntity.ClassId,
            Class = classEntity,
            StartDateTime = start,
            EndDateTime = end,
            Status = SessionStatus.Scheduled.ToString()
        };

    private static DateTime Utc(int hour, int minute)
        => new(2026, 8, 20, hour, minute, 0, DateTimeKind.Utc);
}
