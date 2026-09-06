using FluentAssertions;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Domain.Entities.Assignments;

public sealed class AssignmentAttemptTests
{
    [Fact]
    public void MarkAsSubmitted_InProgress_ClearsScoreAndKeepsSubmitted()
    {
        var submittedAt = DateTime.UtcNow;
        var attempt = new AssignmentAttempt { Status = AttemptStatuses.InProgress };

        attempt.MarkAsSubmitted(submittedAt);

        attempt.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Score.Should().BeNull();
        attempt.SubmittedAt.Should().Be(submittedAt);
        attempt.CanTransitionTo(AttemptStatuses.Graded).Should().BeTrue();
    }

    [Fact]
    public void MarkAsGraded_InProgress_UsesSubmittedThenGradedWorkflow()
    {
        var submittedAt = DateTime.UtcNow;
        var attempt = new AssignmentAttempt { Status = AttemptStatuses.InProgress };

        attempt.MarkAsGraded(8.5m, submittedAt);

        attempt.Status.Should().Be(AttemptStatuses.Graded);
        attempt.Score.Should().Be(8.5m);
        attempt.SubmittedAt.Should().Be(submittedAt);
    }

    [Theory]
    [InlineData(AttemptStatuses.Graded)]
    [InlineData(AttemptStatuses.Expired)]
    public void MarkAsGraded_TerminalState_CannotDowngradeOrRegrade(string terminalStatus)
    {
        var attempt = new AssignmentAttempt { Status = terminalStatus, Score = 7m };

        var act = () => attempt.MarkAsGraded(10m, DateTime.UtcNow);

        act.Should().Throw<InvalidOperationException>();
        attempt.Status.Should().Be(terminalStatus);
        attempt.Score.Should().Be(7m);
    }

    [Fact]
    public void MarkAsExpired_InProgress_ProducesTerminalExpiredState()
    {
        var expiresAt = DateTime.UtcNow;
        var attempt = new AssignmentAttempt { Status = AttemptStatuses.InProgress };

        attempt.MarkAsExpired(3m, expiresAt);

        attempt.Status.Should().Be(AttemptStatuses.Expired);
        attempt.Score.Should().Be(3m);
        attempt.SubmittedAt.Should().Be(expiresAt);
        attempt.CanTransitionTo(AttemptStatuses.Graded).Should().BeFalse();
    }
}
