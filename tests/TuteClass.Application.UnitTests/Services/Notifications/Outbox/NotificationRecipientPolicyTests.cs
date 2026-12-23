using FluentAssertions;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Notifications.Outbox;

public sealed class NotificationRecipientPolicyTests
{
    [Fact]
    public void MembershipRequested_OnlyTeacherInSnapshot()
    {
        var teacher = Guid.NewGuid();
        var other = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.MembershipRequested,
            [teacher, other],
            teacher,
            [Guid.NewGuid()]);

        result.Should().Equal(teacher);
    }

    [Fact]
    public void AssignmentPublished_ExcludesPendingMembers()
    {
        var active = Guid.NewGuid();
        var pending = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.AssignmentPublished,
            [active, pending],
            Guid.NewGuid(),
            [active]);

        result.Should().Equal(active);
    }

    [Fact]
    public void SessionMaterialAdded_ExcludesPendingMembers()
    {
        var active = Guid.NewGuid();
        var pending = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.SessionMaterialAdded,
            [active, pending],
            Guid.NewGuid(),
            [active]);

        result.Should().Equal(active);
    }

    [Fact]
    public void ScheduleRestored_OnlyActiveStudents()
    {
        var active = Guid.NewGuid();
        var pending = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.ScheduleRestored,
            [active, pending],
            Guid.NewGuid(),
            [active]);

        result.Should().Equal(active);
    }

    [Fact]
    public void SubmissionSubmitted_OnlyTeacher()
    {
        var teacher = Guid.NewGuid();
        var student = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.SubmissionSubmitted,
            [teacher, student],
            teacher,
            [student]);

        result.Should().Equal(teacher);
    }

    [Theory]
    [InlineData(NotificationEventTypes.ScheduleDeleted)]
    [InlineData(NotificationEventTypes.AssignmentDueSoon)]
    [InlineData(NotificationEventTypes.AssignmentGraded)]
    [InlineData(NotificationEventTypes.AttendanceAbsenceWarning)]
    public void StudentEvents_OnlyActiveStudents(string eventType)
    {
        var active = Guid.NewGuid();
        var left = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            eventType,
            [active, left],
            Guid.NewGuid(),
            [active]);

        result.Should().Equal(active);
    }

    [Theory]
    [InlineData(NotificationEventTypes.AssignmentDeadlinePassed)]
    [InlineData(NotificationEventTypes.AttendanceAbsenceExceeded)]
    public void TeacherEvents_OnlyClassTeacher(string eventType)
    {
        var teacher = Guid.NewGuid();
        var formerTeacher = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            eventType,
            [formerTeacher, teacher],
            teacher,
            []);

        result.Should().Equal(teacher);
    }

    [Fact]
    public void EmptySnapshot_IsNoOp()
    {
        NotificationRecipientPolicy.ShouldEnqueue(
            NotificationEventTypes.ScheduleCreated,
            []).Should().BeFalse();
    }

    [Fact]
    public void ApproveKeepsStudentRecipientWithoutActiveFilter()
    {
        var student = Guid.NewGuid();
        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.MembershipApproved,
            [student],
            Guid.NewGuid(),
            []);

        result.Should().Equal(student);
    }

    [Fact]
    public void ChatMentioned_KeepsSnapshotIncludingTeacher()
    {
        var teacher = Guid.NewGuid();
        var student = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.ChatMentioned,
            [teacher, student],
            teacher,
            [student]);

        result.Should().BeEquivalentTo([teacher, student]);
    }
}
