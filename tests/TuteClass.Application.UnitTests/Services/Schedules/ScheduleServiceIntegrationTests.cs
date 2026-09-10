using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class ScheduleServiceIntegrationTests
{
    [Fact]
    public async Task UpdateSession_WithRealRepository_PersistsLinearOrderAndIdentity()
    {
        await using var db = CreateDbContext();
        var data = CreateData();
        db.AddRange(data.Role, data.User, data.Teacher, data.Subject, data.Class, data.Settings);
        db.AddRange(data.First, data.Second);
        await db.SaveChangesAsync();
        var firstSessionId = data.First.SessionId;
        var firstLessonId = data.First.Lesson!.LessonId;
        var secondSessionId = data.Second.SessionId;
        var secondLessonId = data.Second.Lesson!.LessonId;
        var sut = CreateService(db, data.User.UserId);
        var target = Utc(2026, 8, 23, 1, 0);

        await sut.UpdateSessionAsync(
            firstSessionId,
            new UpdateSessionInput(target, target.AddMinutes(90), "Phòng mới", null));

        db.ChangeTracker.Clear();
        var sessions = await db.ClassSessions
            .Include(session => session.Lesson)
            .OrderBy(session => session.StartDateTime)
            .ToListAsync();
        sessions.Select(session => session.SessionId).Should().Equal(firstSessionId, secondSessionId);
        sessions[0].Lesson!.LessonId.Should().Be(firstLessonId);
        sessions[1].Lesson!.LessonId.Should().Be(secondLessonId);
        sessions[0].StartDateTime.Should().Be(Utc(2026, 8, 22, 1, 0));
        sessions[1].StartDateTime.Should().Be(target);
    }

    [Fact]
    public async Task UpdateSession_WithRealRepository_CompletedSessionRollsBackBeforeSave()
    {
        await using var db = CreateDbContext();
        var data = CreateData();
        data.Second.Status = SessionStatus.Completed.ToString();
        db.AddRange(data.Role, data.User, data.Teacher, data.Subject, data.Class, data.Settings);
        db.AddRange(data.First, data.Second);
        await db.SaveChangesAsync();
        var originalStart = data.First.StartDateTime;
        var sut = CreateService(db, data.User.UserId);
        var target = Utc(2026, 8, 23, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            data.First.SessionId,
            new UpdateSessionInput(target, target.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.SequenceLocked");
        db.ChangeTracker.Clear();
        (await db.ClassSessions.SingleAsync(session => session.SessionId == data.First.SessionId))
            .StartDateTime.Should().Be(originalStart);
    }

    [Fact]
    public async Task UpdatePattern_WithRealRepository_RoundTripKeepsSessionsInOriginalWeeks()
    {
        await using var db = CreateDbContext();
        var data = CreateData();
        var pattern = new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = data.Class.ClassId,
            Class = data.Class,
            DaysOfWeek = "Tuesday",
            StartTime = "08:00",
            EndTime = "09:30",
            StartDate = new DateTime(2026, 9, 29, 0, 0, 0, DateTimeKind.Utc),
            RepeatEndType = "Occurrences",
            Occurrences = 3
        };
        var sessions = Enumerable.Range(0, 3)
            .Select(index => CreateSession(
                data.Class,
                Utc(2026, 9, 29, 1, 0).AddDays(index * 7),
                $"Buổi {index + 1}"))
            .ToList();
        sessions.ForEach(session => session.PatternId = pattern.PatternId);
        db.AddRange(data.Role, data.User, data.Teacher, data.Subject, data.Class, data.Settings, pattern);
        db.AddRange(sessions);
        await db.SaveChangesAsync();
        var sessionIds = sessions.Select(session => session.SessionId).ToList();
        var lessonIds = sessions.Select(session => session.Lesson!.LessonId).ToList();
        var sut = CreateService(db, data.User.UserId);

        var forward = await sut.UpdatePatternAsync(
            pattern.PatternId,
            PatternInput(
                DayOfWeek.Wednesday,
                pattern.StartDate,
                pattern.StartDate,
                occurrences: 3));
        var backward = await sut.UpdatePatternAsync(
            forward.PatternId,
            PatternInput(
                DayOfWeek.Tuesday,
                new DateTime(2026, 9, 30),
                new DateTime(2026, 9, 30),
                occurrences: 3));

        db.ChangeTracker.Clear();
        var persisted = await db.ClassSessions
            .Include(session => session.Lesson)
            .OrderBy(session => session.StartDateTime)
            .ToListAsync();
        persisted.Select(session => session.SessionId).Should().Equal(sessionIds);
        persisted.Select(session => session.Lesson!.LessonId).Should().Equal(lessonIds);
        persisted.Select(session => session.StartDateTime).Should().Equal(
            Utc(2026, 9, 29, 1, 0),
            Utc(2026, 10, 6, 1, 0),
            Utc(2026, 10, 13, 1, 0));
        persisted.Should().OnlyContain(session =>
            session.PatternId == backward.PatternId && !session.IsDeleted);
        forward.CreatedCount.Should().Be(0);
        forward.DeletedCount.Should().Be(0);
        backward.CreatedCount.Should().Be(0);
        backward.DeletedCount.Should().Be(0);
    }

    private static ScheduleService CreateService(ApplicationDbContext db, Guid userId)
    {
        var clock = Mock.Of<IDateTime>(value =>
            value.UtcNow == new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));

        return new ScheduleService(
            new ScheduleRepository(db),
            new ClassRepository(db),
            new UserRepository(db),
            db,
            new AssignmentRepository(db),
            new UpdateSessionInputValidator(),
            new UpdateSessionStatusInputValidator(),
            new UpdatePatternInputValidator(clock),
            new ConvertToRecurringInputValidator(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            clock,
            new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance,
            Mock.Of<INotificationOutboxWriter>());
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static TestData CreateData()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var role = new Role { RoleId = 2, RoleName = RoleNames.Teacher };
        var user = new User { UserId = userId, RoleId = role.RoleId, Role = role };
        var teacher = new TeacherProfile { TeacherId = teacherId, UserId = userId, User = user };
        user.TeacherProfile = teacher;
        var subject = new Subject { SubjectId = subjectId, SubjectName = "Math" };
        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Math 9A",
            NormalizedClassName = "MATH 9A",
            Teacher = teacher,
            Subject = subject
        };
        var settings = new ClassSettings { ClassId = classId, Class = classEntity, SessionDurationMinutes = 90 };
        classEntity.ClassSettings = settings;
        var first = CreateSession(classEntity, Utc(2026, 8, 21, 1, 0), "Buổi 1");
        var second = CreateSession(classEntity, Utc(2026, 8, 22, 1, 0), "Buổi 2");
        return new TestData(role, user, teacher, subject, classEntity, settings, first, second);
    }

    private static ClassSession CreateSession(ClassEntity classEntity, DateTime start, string title)
    {
        var session = new ClassSession
        {
            SessionId = Guid.NewGuid(),
            ClassId = classEntity.ClassId,
            Class = classEntity,
            StartDateTime = start,
            EndDateTime = start.AddMinutes(90),
            Status = SessionStatus.Scheduled.ToString()
        };
        session.Lesson = new Lesson
        {
            LessonId = Guid.NewGuid(),
            SessionId = session.SessionId,
            Session = session,
            Title = title
        };
        return session;
    }

    private static UpdatePatternInput PatternInput(
        DayOfWeek dayOfWeek,
        DateTime startDate,
        DateTime effectiveFrom,
        int occurrences)
        => new(
            [dayOfWeek],
            "08:00",
            "09:30",
            "Occurrences",
            occurrences,
            null,
            "Phòng 202",
            null,
            effectiveFrom,
            startDate);

    private static DateTime Utc(int year, int month, int day, int hour, int minute)
        => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private sealed record TestData(
        Role Role,
        User User,
        TeacherProfile Teacher,
        Subject Subject,
        ClassEntity Class,
        ClassSettings Settings,
        ClassSession First,
        ClassSession Second);
}
