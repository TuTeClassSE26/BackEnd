using FluentAssertions;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class ScheduleReconcileHelperTests
{
    private readonly ScheduleReconcileHelper _sut = new();

    [Fact]
    public void Reconcile_SameDayScheduled_IsUpdate()
    {
        var date = new DateTime(2026, 8, 24);
        var session = Scheduled(date, 8, 0);
        var occurrence = Occurrence(date, 9, 0);

        var plan = _sut.Reconcile([session], [occurrence], date);

        plan.Update.Should().ContainSingle(item => item.Session.SessionId == session.SessionId);
        plan.Create.Should().BeEmpty();
        plan.Cancel.Should().BeEmpty();
    }

    [Fact]
    public void Reconcile_ScheduledNoLongerMatching_IsCancel()
    {
        var date = new DateTime(2026, 8, 24);
        var session = Scheduled(date, 8, 0);
        var otherDay = Occurrence(date.AddDays(2), 8, 0);

        var plan = _sut.Reconcile([session], [otherDay], date);

        plan.Cancel.Should().ContainSingle(item => item.SessionId == session.SessionId);
        plan.Create.Should().ContainSingle();
    }

    [Fact]
    public void Reconcile_CompletedAndLessonData_AreKept()
    {
        var date = new DateTime(2026, 8, 24);
        var completed = Scheduled(date, 8, 0);
        completed.Status = SessionStatus.Completed.ToString();
        var withLesson = Scheduled(date.AddDays(2), 8, 0);
        withLesson.Lesson = new Lesson { Title = "Algebra" };

        var plan = _sut.Reconcile(
            [completed, withLesson],
            [Occurrence(date, 9, 0), Occurrence(date.AddDays(2), 9, 0)],
            date);

        plan.Keep.Should().HaveCount(2);
        plan.Update.Should().BeEmpty();
        plan.Cancel.Should().BeEmpty();
        plan.Create.Should().BeEmpty();
    }

    [Fact]
    public void Reconcile_EmptyLesson_DoesNotProtect()
    {
        var date = new DateTime(2026, 8, 24);
        var session = Scheduled(date, 8, 0);
        session.Lesson = new Lesson { Title = string.Empty };

        var plan = _sut.Reconcile([session], [Occurrence(date.AddDays(1), 8, 0)], date);

        plan.Cancel.Should().ContainSingle();
    }

    [Fact]
    public void Reconcile_BeforeEffectiveFrom_IsKeep()
    {
        var session = Scheduled(new DateTime(2026, 8, 17), 8, 0);
        var occurrence = Occurrence(new DateTime(2026, 8, 24), 8, 0);

        var plan = _sut.Reconcile([session], [occurrence], new DateTime(2026, 8, 24));

        plan.Keep.Should().ContainSingle(item => item.SessionId == session.SessionId);
        plan.Create.Should().ContainSingle();
    }

    private static ClassSession Scheduled(DateTime date, int hour, int minute)
        => new()
        {
            SessionId = Guid.NewGuid(),
            ClassId = Guid.NewGuid(),
            StartDateTime = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Utc),
            EndDateTime = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Utc).AddMinutes(90),
            Status = SessionStatus.Scheduled.ToString(),
            Lesson = new Lesson { Title = string.Empty }
        };

    private static ScheduleOccurrence Occurrence(DateTime date, int hour, int minute)
    {
        var start = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Utc);
        return new ScheduleOccurrence(date.Date, start, start.AddMinutes(90));
    }
}
