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

    [Fact]
    public async Task UpdatePattern_RepeatedWeekdayEdits_KeepOneSeriesWithoutExtraOrConflictingSessions()
    {
        await using var db = CreateDbContext();
        var data = CreateData();
        var pattern = new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = data.Class.ClassId,
            Class = data.Class,
            DaysOfWeek = "Monday,Wednesday",
            StartTime = "08:00",
            EndTime = "09:30",
            StartDate = new DateTime(2026, 9, 7, 0, 0, 0, DateTimeKind.Utc),
            RepeatEndType = "Occurrences",
            Occurrences = 4
        };
        var sessions = new[] { 7, 9, 14, 16 }
            .Select(day => CreateSession(data.Class, Utc(2026, 9, day, 1, 0), $"Buổi {day}"))
            .ToList();
        sessions.ForEach(session => session.PatternId = pattern.PatternId);
        db.AddRange(data.Role, data.User, data.Teacher, data.Subject, data.Class, data.Settings, pattern);
        db.AddRange(sessions);
        await db.SaveChangesAsync();
        var sut = CreateService(db, data.User.UserId);

        // Sửa T2 -> T3 rồi T3 -> T2 (từ buổi đầu tiên).
        await EditSeriesFrom(db, sut, 7, DayOfWeek.Tuesday, DayOfWeek.Wednesday);
        (await ActiveDays(db)).Should().Equal(8, 9, 15, 16);
        await EditSeriesFrom(db, sut, 8, DayOfWeek.Monday, DayOfWeek.Wednesday);
        (await ActiveDays(db)).Should().Equal(7, 9, 14, 16);

        // Sửa từ buổi thứ 4 (9/9): T4 -> T3. Buổi T2 cùng tuần giữ nguyên, không sinh buổi dư.
        await EditSeriesFrom(db, sut, 9, DayOfWeek.Monday, DayOfWeek.Tuesday);
        (await ActiveDays(db)).Should().Equal(7, 8, 14, 15);

        // Sửa ngược T3 -> T4 không được báo trùng với chính buổi T2 của lớp.
        await EditSeriesFrom(db, sut, 8, DayOfWeek.Monday, DayOfWeek.Wednesday);
        (await ActiveDays(db)).Should().Equal(7, 9, 14, 16);

        // Toàn bộ buổi tương lai vẫn thuộc một pattern, nên sửa từ buổi đầu áp dụng cho cả chuỗi.
        db.ChangeTracker.Clear();
        (await db.ClassSessions.Where(session => !session.IsDeleted).Select(session => session.PatternId).Distinct().CountAsync())
            .Should().Be(1);
        await EditSeriesFrom(db, sut, 7, DayOfWeek.Tuesday, DayOfWeek.Wednesday);
        (await ActiveDays(db)).Should().Equal(8, 9, 15, 16);
    }

    [Fact]
    public async Task PreviewPatternUpdate_MatchesSavedResultAndDoesNotPersist()
    {
        await using var db = CreateDbContext();
        var data = CreateData();
        var pattern = new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = data.Class.ClassId,
            Class = data.Class,
            DaysOfWeek = "Monday,Wednesday",
            StartTime = "08:00",
            EndTime = "09:30",
            StartDate = new DateTime(2026, 9, 7, 0, 0, 0, DateTimeKind.Utc),
            RepeatEndType = "Occurrences",
            Occurrences = 5
        };
        var sessions = new[] { 7, 9, 14, 16, 21 }
            .Select(day => CreateSession(data.Class, Utc(2026, 9, day, 1, 0), $"Buổi {day}"))
            .ToList();
        sessions.ForEach(session => session.PatternId = pattern.PatternId);
        db.AddRange(data.Role, data.User, data.Teacher, data.Subject, data.Class, data.Settings, pattern);
        db.AddRange(sessions);
        await db.SaveChangesAsync();
        var sut = CreateService(db, data.User.UserId);
        var input = SeriesInput(pattern, new DateTime(2026, 9, 7), DayOfWeek.Monday, DayOfWeek.Thursday);

        var preview = await sut.PreviewPatternUpdateAsync(pattern.PatternId, input);

        (await ActiveDays(db)).Should().Equal(7, 9, 14, 16, 21);
        preview.Slots.Select(slot => slot.StartDateTime.Day).Should().Equal(7, 10, 14, 17, 21);
        preview.CreatedCount.Should().Be(0);
        preview.ConflictMessage.Should().BeNull();

        db.ChangeTracker.Clear();
        var result = await sut.UpdatePatternAsync(pattern.PatternId, input);

        (await ActiveDays(db)).Should().Equal(preview.Slots.Select(slot => slot.StartDateTime.Day));
        result.CreatedCount.Should().Be(preview.CreatedCount);
        result.DeletedCount.Should().Be(preview.DeletedCount);
    }

    private static async Task EditSeriesFrom(
        ApplicationDbContext db,
        ScheduleService sut,
        int day,
        params DayOfWeek[] days)
    {
        db.ChangeTracker.Clear();
        var target = new DateTime(2026, 9, day);
        var session = (await db.ClassSessions.Where(item => !item.IsDeleted).ToListAsync())
            .Single(item => item.StartDateTime.AddHours(7).Date == target);
        var pattern = await db.SchedulePatterns.SingleAsync(item => item.PatternId == session.PatternId);
        await sut.UpdatePatternAsync(pattern.PatternId, SeriesInput(pattern, target, days));
    }

    private static UpdatePatternInput SeriesInput(SchedulePattern pattern, DateTime effectiveFrom, params DayOfWeek[] days)
        => new(days, "08:00", "09:30", pattern.RepeatEndType, pattern.Occurrences, null,
            "Phòng 202", null, effectiveFrom, pattern.StartDate);

    private static async Task<int[]> ActiveDays(ApplicationDbContext db)
    {
        db.ChangeTracker.Clear();
        return (await db.ClassSessions.Where(session => !session.IsDeleted).ToListAsync())
            .OrderBy(session => session.StartDateTime)
            .Select(session => session.StartDateTime.AddHours(7).Day)
            .ToArray();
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
