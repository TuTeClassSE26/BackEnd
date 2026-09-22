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
