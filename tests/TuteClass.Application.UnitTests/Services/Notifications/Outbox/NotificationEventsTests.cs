using FluentAssertions;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Notifications.Outbox;

public sealed class NotificationEventsTests
{
    private const string ClassName = "Toán Demo";

    [Fact]
    public void BuildScheduleUpdatedBody_TimeChanged_IncludesVietnamRange()
    {
        var oldStart = Utc(2026, 9, 12, 7, 0);
        var oldEnd = Utc(2026, 9, 12, 8, 30);
        var newStart = Utc(2026, 9, 13, 7, 0);
        var newEnd = Utc(2026, 9, 13, 8, 30);

        var body = NotificationEvents.BuildScheduleUpdatedBody(
            ClassName,
            oldStart,
            oldEnd,
            newStart,
            newEnd,
            "Phòng A",
            "Phòng A",
            null,
            null);

        body.Should().Be("Buổi học lớp Toán Demo chuyển sang 14:00–15:30 Chủ nhật 13/09/2026.");
    }

    [Fact]
    public void BuildScheduleUpdatedBody_LocationChanged_IncludesNewLocation()
    {
        var start = Utc(2026, 9, 12, 7, 0);
        var end = Utc(2026, 9, 12, 8, 30);

        var body = NotificationEvents.BuildScheduleUpdatedBody(
            ClassName,
            start,
            end,
            start,
            end,
            "Phòng A",
            "Phòng B101",
            null,
            null);

        body.Should().Be("Địa điểm buổi học lớp Toán Demo: Phòng B101.");
    }

    [Fact]
    public void BuildScheduleUpdatedBody_LocationCleared_SaysRemoved()
    {
        var start = Utc(2026, 9, 12, 7, 0);
        var end = Utc(2026, 9, 12, 8, 30);

        var body = NotificationEvents.BuildScheduleUpdatedBody(
            ClassName,
            start,
            end,
            start,
            end,
            "Phòng A",
            null,
            null,
            null);

        body.Should().Be("Địa điểm buổi học lớp Toán Demo đã được bỏ.");
    }

    [Fact]
    public void BuildScheduleUpdatedBody_TimeAndLocationChanged_CombinesBoth()
    {
        var oldStart = Utc(2026, 9, 12, 7, 0);
        var oldEnd = Utc(2026, 9, 12, 8, 30);
        var newStart = Utc(2026, 9, 12, 8, 0);
        var newEnd = Utc(2026, 9, 12, 9, 30);

        var body = NotificationEvents.BuildScheduleUpdatedBody(
            ClassName,
            oldStart,
            oldEnd,
            newStart,
            newEnd,
            "Phòng A",
            "Phòng B101",
            null,
            null);

        body.Should().Be("Buổi học lớp Toán Demo chuyển sang 15:00–16:30 Thứ 7 12/09/2026, địa điểm: Phòng B101.");
    }

    [Fact]
    public void BuildScheduleUpdatedBody_OnlyMeetingLinkChanged_MentionsLink()
    {
        var start = Utc(2026, 9, 12, 7, 0);
        var end = Utc(2026, 9, 12, 8, 30);

        var body = NotificationEvents.BuildScheduleUpdatedBody(
            ClassName,
            start,
            end,
            start,
            end,
            "Phòng A",
            "Phòng A",
            null,
            "https://meet.example.com/class");

        body.Should().Be("Link học buổi lớp Toán Demo đã được cập nhật.");
    }

    [Fact]
    public void BuildScheduleUpdatedBody_Unchanged_KeepsGenericFallback()
    {
        var start = Utc(2026, 9, 12, 7, 0);
        var end = Utc(2026, 9, 12, 8, 30);

        var body = NotificationEvents.BuildScheduleUpdatedBody(
            ClassName,
            start,
            end,
            start,
            end,
            "Phòng A",
            "Phòng A",
            "https://meet.example.com/a",
            "https://meet.example.com/a");

        body.Should().Be("Buổi học của lớp Toán Demo đã được cập nhật thời gian hoặc địa điểm.");
    }

    [Fact]
    public void BuildScheduleCancelledBody_IncludesVietnamSlotAndWeekday()
    {
        var start = Utc(2026, 9, 11, 5, 0);
        var end = Utc(2026, 9, 11, 6, 30);

        var body = NotificationEvents.BuildScheduleCancelledBody(ClassName, start, end);

        body.Should().Be("Buổi học lớp Toán Demo 12:00–13:30 Thứ 6 11/09/2026 đã bị hủy.");
    }

    [Fact]
    public void BuildScheduleRestoredBody_IncludesVietnamSlotAndWeekday()
    {
        var start = Utc(2026, 9, 11, 5, 0);
        var end = Utc(2026, 9, 11, 6, 30);

        var body = NotificationEvents.BuildScheduleRestoredBody(ClassName, start, end);

        body.Should().Be("Buổi học lớp Toán Demo 12:00–13:30 Thứ 6 11/09/2026 đã được khôi phục.");
    }

    [Fact]
    public void BuildAssignmentPublishedBody_IncludesSessionAndDeadline()
    {
        var sessionStart = Utc(2026, 9, 11, 5, 0);
        var sessionEnd = Utc(2026, 9, 11, 6, 30);
        var deadline = Utc(2026, 9, 12, 16, 59);

        var body = NotificationEvents.BuildAssignmentPublishedBody(
            "Kiểm tra 15p",
            sessionStart,
            sessionEnd,
            deadline);

        body.Should().Be(
            "Bài \"Kiểm tra 15p\" đã được giao cho buổi 12:00–13:30 Thứ 6 11/09/2026, hạn nộp 23:59 12/09/2026.");
    }

    [Fact]
    public void ScheduleChanged_WithSession_PointsToSession()
    {
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var command = NotificationEvents.ScheduleChanged(
            NotificationEventTypes.ScheduleUpdated, "key", classId, ClassName, [Guid.NewGuid()], "t", "s", sessionId);

        command.RelatedEntityType.Should().Be("ClassSession");
        command.RelatedEntityId.Should().Be(sessionId);
        command.ClassId.Should().Be(classId);
    }

    [Fact]
    public void ScheduleChanged_WithoutSession_PointsToClass()
    {
        var classId = Guid.NewGuid();

        var command = NotificationEvents.ScheduleChanged(
            NotificationEventTypes.ScheduleDeleted, "key", classId, ClassName, [Guid.NewGuid()], "t", "s");

        command.RelatedEntityType.Should().Be("Class");
        command.RelatedEntityId.Should().Be(classId);
    }

    [Fact]
    public void AssignmentDueSoon_KeyChangesWithDeadline()
    {
        var assignmentId = Guid.NewGuid();
        var first = NotificationEvents.AssignmentDueSoon(
            assignmentId, Guid.NewGuid(), ClassName, "Bài 1", Utc(2026, 9, 12, 16, 59), [Guid.NewGuid()]);
        var moved = NotificationEvents.AssignmentDueSoon(
            assignmentId, Guid.NewGuid(), ClassName, "Bài 1", Utc(2026, 9, 13, 16, 59), [Guid.NewGuid()]);

        first.OperationKey.Should().NotBe(moved.OperationKey);
        first.Category.Should().Be(NotificationCategory.Assignment);
        first.RelatedEntityType.Should().Be("Assignment");
        first.Summary.Should().Contain("23:59 12/09/2026");
    }

    [Fact]
    public void AssignmentDeadlinePassed_SummaryShowsSubmittedOverTotal()
    {
        var command = NotificationEvents.AssignmentDeadlinePassed(
            Guid.NewGuid(), Guid.NewGuid(), ClassName, "Bài 1", Utc(2026, 9, 12, 16, 59), 7, 12, Guid.NewGuid());

        command.Summary.Should().Contain("7/12 học sinh đã làm bài");
        command.Category.Should().Be(NotificationCategory.Submission);
        command.RelatedEntityType.Should().Be("Assignment");
    }

    [Fact]
    public void AssignmentGraded_PointsToAttemptResult()
    {
        var attemptId = Guid.NewGuid();
        var command = NotificationEvents.AssignmentGraded(attemptId, Guid.NewGuid(), ClassName, "Bài 1", Guid.NewGuid());

        command.Category.Should().Be(NotificationCategory.Result);
        command.RelatedEntityType.Should().Be("AssignmentAttempt");
        command.RelatedEntityId.Should().Be(attemptId);
        command.OperationKey.Should().Be($"assignment.graded:{attemptId:D}");
    }

    [Fact]
    public void AttendanceAbsenceWarning_KeyedPerMilestone()
    {
        var classStudentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var at10 = NotificationEvents.AttendanceAbsenceWarning(classStudentId, classId, ClassName, 10, 2, 20, Guid.NewGuid());
        var at15 = NotificationEvents.AttendanceAbsenceWarning(classStudentId, classId, ClassName, 15, 3, 20, Guid.NewGuid());

        at10.OperationKey.Should().NotBe(at15.OperationKey);
        at10.Category.Should().Be(NotificationCategory.Attendance);
        at10.Summary.Should().Be("Bạn đã nghỉ 2/20 buổi của lớp Toán Demo.");
    }

    [Fact]
    public void AttendanceAbsenceExceeded_PointsToStudentProfile()
    {
        var studentId = Guid.NewGuid();
        var command = NotificationEvents.AttendanceAbsenceExceeded(
            Guid.NewGuid(), studentId, Guid.NewGuid(), ClassName, "Nguyễn An", 6, 20, Guid.NewGuid());

        command.RelatedEntityType.Should().Be("Student");
        command.RelatedEntityId.Should().Be(studentId);
        command.Summary.Should().Be("Nguyễn An đã nghỉ 6/20 buổi của lớp Toán Demo.");
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute)
        => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);
}
