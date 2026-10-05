using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class AssignmentDeadlineNotificationTests
{
    private readonly Mock<IAssignmentRepository> _assignments = new();
    private readonly Mock<IClassRepository> _classes = new();
    private readonly Mock<INotificationOutboxWriter> _writer = new();
    private readonly List<NotificationOutboxEnqueueCommand> _enqueued = [];
    private readonly Guid _classId = Guid.NewGuid();
    private readonly Guid _teacherUserId = Guid.NewGuid();

    public AssignmentDeadlineNotificationTests()
    {
        _writer.Setup(x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationOutboxEnqueueCommand, CancellationToken>((command, _) => _enqueued.Add(command))
            .Returns(Task.CompletedTask);
        _assignments.Setup(x => x.GetPublishedAssignmentsWithDeadlineBetweenAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _assignments.Setup(x => x.GetInProgressAttemptIdsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _classes.Setup(x => x.GetTeacherUserIdForClassAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_teacherUserId);
        _classes.Setup(x => x.GetByIdAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = _classId, ClassName = "Toán 9A" });
    }

    [Fact]
    public async Task DueSoon_NotifiesStudentsWhoHaveNotSubmitted()
    {
        var candidate = Candidate(DateTime.UtcNow.AddDays(2));
        var pendingStudent = Guid.NewGuid();
        _assignments.Setup(x => x.GetPublishedAssignmentsWithDeadlineBetweenAsync(
                It.Is<DateTime>(from => from <= DateTime.UtcNow),
                It.Is<DateTime>(to => to > DateTime.UtcNow.AddDays(2)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([candidate]);
        _assignments.Setup(x => x.GetActiveStudentUserIdsWithoutSubmissionAsync(candidate.AssignmentId, _classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([pendingStudent]);

        await CreateService().ProcessDeadlineNotificationsAsync();

        var command = _enqueued.Should().ContainSingle(c => c.EventType == NotificationEventTypes.AssignmentDueSoon).Subject;
        command.RecipientUserIds.Should().Equal(pendingStudent);
        command.RelatedEntityId.Should().Be(candidate.AssignmentId);
    }

    [Fact]
    public async Task DeadlinePassed_NotifiesTeacherWithSubmittedOverTotal()
    {
        var candidate = Candidate(DateTime.UtcNow.AddMinutes(-5));
        _assignments.Setup(x => x.GetPublishedAssignmentsWithDeadlineBetweenAsync(
                It.Is<DateTime>(from => from < DateTime.UtcNow.AddDays(-6)),
                It.Is<DateTime>(to => to <= DateTime.UtcNow),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([candidate]);
        _assignments.Setup(x => x.GetSubmissionCountsAsync(candidate.AssignmentId, _classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignmentSubmissionCounts(3, 5));

        await CreateService().ProcessDeadlineNotificationsAsync();

        var command = _enqueued.Should().ContainSingle(c => c.EventType == NotificationEventTypes.AssignmentDeadlinePassed).Subject;
        command.RecipientUserIds.Should().Equal(_teacherUserId);
        command.Summary.Should().Contain("3/5 học sinh đã làm bài");
    }

    [Fact]
    public async Task GradingCompleted_AfterDeadline_NotifiesEachGradedStudent()
    {
        var assignment = PublishedAssignment(DateTime.UtcNow.AddHours(-1));
        var recipients = new[] { new GradedAttemptRecipient(Guid.NewGuid(), Guid.NewGuid()), new GradedAttemptRecipient(Guid.NewGuid(), Guid.NewGuid()) };
        SetupGrading(assignment, awaitingGrading: false, scoresVisible: true, recipients);

        await CreateService().TryNotifyGradingCompletedAsync(assignment.AssignmentId);

        _enqueued.Where(c => c.EventType == NotificationEventTypes.AssignmentGraded)
            .Select(c => (c.RelatedEntityId, c.RecipientUserIds.Single()))
            .Should().BeEquivalentTo(recipients.Select(r => ((Guid?)r.AttemptId, r.StudentUserId)));
    }

    [Fact]
    public async Task GradingCompleted_SkipsWhileAttemptsAwaitGrading()
    {
        var assignment = PublishedAssignment(DateTime.UtcNow.AddHours(-1));
        SetupGrading(assignment, awaitingGrading: true, scoresVisible: true, [new GradedAttemptRecipient(Guid.NewGuid(), Guid.NewGuid())]);

        await CreateService().TryNotifyGradingCompletedAsync(assignment.AssignmentId);

        _enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task GradingCompleted_SkipsBeforeDeadlineUnlessAllSubmitted()
    {
        var assignment = PublishedAssignment(DateTime.UtcNow.AddDays(1));
        SetupGrading(assignment, awaitingGrading: false, scoresVisible: true, [new GradedAttemptRecipient(Guid.NewGuid(), Guid.NewGuid())]);
        _assignments.Setup(x => x.HaveAllStudentsSubmittedAsync(assignment.AssignmentId, _classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await CreateService().TryNotifyGradingCompletedAsync(assignment.AssignmentId);

        _enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task GradingCompleted_SkipsWhenClassHidesScores()
    {
        var assignment = PublishedAssignment(DateTime.UtcNow.AddHours(-1));
        SetupGrading(assignment, awaitingGrading: false, scoresVisible: false, [new GradedAttemptRecipient(Guid.NewGuid(), Guid.NewGuid())]);

        await CreateService().TryNotifyGradingCompletedAsync(assignment.AssignmentId);

        _enqueued.Should().BeEmpty();
    }

    private void SetupGrading(Assignment assignment, bool awaitingGrading, bool scoresVisible, IReadOnlyList<GradedAttemptRecipient> recipients)
    {
        _assignments.Setup(x => x.GetAssignmentByIdAsync(assignment.AssignmentId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignments.Setup(x => x.HasAttemptsAwaitingGradingAsync(assignment.AssignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(awaitingGrading);
        _assignments.Setup(x => x.IsClassScoreVisibleAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(scoresVisible);
        _assignments.Setup(x => x.GetGradedAttemptRecipientsAsync(assignment.AssignmentId, _classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(recipients);
    }

    private AssignmentDeadlineCandidate Candidate(DateTime deadline)
        => new(Guid.NewGuid(), _classId, "Toán 9A", "Kiểm tra 15 phút", deadline);

    private Assignment PublishedAssignment(DateTime deadline)
        => new()
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = _classId,
            Title = "Kiểm tra 15 phút",
            Status = AssignmentStatuses.Published,
            Deadline = deadline
        };

    private TuteClass.Application.Services.Assignments.AssignmentService CreateService()
        => AssignmentServiceFactory.Create(
            Mock.Of<ICurrentUser>(),
            Mock.Of<IUserRepository>(),
            _assignments.Object,
            classRepository: _classes.Object,
            notificationOutboxWriter: _writer.Object);
}
