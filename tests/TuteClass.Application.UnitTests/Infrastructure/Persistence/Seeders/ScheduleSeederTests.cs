using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class ScheduleSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesUniqueRecurringAndSessionEditApiData()
    {
        await using var db = CreateDbContext();
        var sut = new ScheduleSeeder(NullLogger<ScheduleSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);

        var sessions = await db.ClassSessions
            .IgnoreQueryFilters()
            .ToListAsync();
        sessions.Should().HaveCount(25);
        sessions.Select(session => session.SessionId).Should().OnlyHaveUniqueItems();

        var editable = sessions.Single(
            session => session.SessionId == SeedConstants.ScheduleTestEditableSessionId);
        editable.PatternId.Should().BeNull();
        editable.Status.Should().Be(SessionStatus.Scheduled.ToString());
        (editable.EndDateTime - editable.StartDateTime).Should().Be(TimeSpan.FromMinutes(90));

        var convertSession = sessions.Single(
            session => session.SessionId == SeedConstants.ScheduleTestConvertToRecurringSessionId);
        convertSession.PatternId.Should().BeNull();
        convertSession.Status.Should().Be(SessionStatus.Scheduled.ToString());
        (convertSession.EndDateTime - convertSession.StartDateTime).Should().Be(TimeSpan.FromMinutes(90));

        var noLesson = sessions.Single(
            session => session.SessionId == SeedConstants.ScheduleTestNoLessonSessionId);
        noLesson.Status.Should().Be(SessionStatus.Scheduled.ToString());

        sessions.Single(session => session.SessionId == SeedConstants.ScheduleTestCompletedSessionId)
            .Status.Should().Be(SessionStatus.Completed.ToString());
        var cancelled = sessions.Single(
            session => session.SessionId == SeedConstants.ScheduleTestCancelledSessionId);
        cancelled.Status.Should().Be(SessionStatus.Cancelled.ToString());
        cancelled.CancellationReason.Should().Be("Giáo viên bận công việc đột xuất");
        var deleted = sessions.Single(session => session.SessionId == SeedConstants.ScheduleTestDeletedSessionId);
        deleted.Status.Should().Be(SessionStatus.Scheduled.ToString());
        deleted.IsDeleted.Should().BeTrue();

        sessions.Single(session => session.SessionId == SeedConstants.ScheduleTestRecurringMonScheduledId)
            .PatternId.Should().Be(SeedConstants.PatternRecurringEditId);
        sessions.Single(session => session.SessionId == SeedConstants.ScheduleTestRecurringMonCompletedId)
            .Status.Should().Be(SessionStatus.Completed.ToString());

        var editableLesson = await db.Lessons
            .IgnoreQueryFilters()
            .SingleAsync(lesson => lesson.LessonId == SeedConstants.ScheduleTestEditableLessonId);
        editableLesson.SessionId.Should().Be(SeedConstants.ScheduleTestEditableSessionId);
        (await db.Lessons
                .IgnoreQueryFilters()
                .AnyAsync(lesson => lesson.SessionId == SeedConstants.ScheduleTestNoLessonSessionId))
            .Should().BeFalse();
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicateData()
    {
        await using var db = CreateDbContext();
        var sut = new ScheduleSeeder(NullLogger<ScheduleSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        (await db.ClassSessions.IgnoreQueryFilters().CountAsync()).Should().Be(25);
        (await db.Lessons.IgnoreQueryFilters().CountAsync()).Should().Be(16);
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
