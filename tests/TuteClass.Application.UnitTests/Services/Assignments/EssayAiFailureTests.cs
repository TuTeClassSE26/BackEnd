using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayAiFailureTests
{
    private const string PreviousAiJson = "{\"suggested_score\":3,\"step_evaluations\":[]}";

    [Fact]
    public void Mark_KeepsPreviousAiSuggestion()
    {
        var (attempt, questionId) = Attempt(answer => { answer.AiSuggestedScore = 3m; answer.AiFeedbackJson = PreviousAiJson; answer.GradingStatus = GradingStatuses.AiSuggested; });

        Assert.False(EssayAiFailure.Mark(attempt, questionId, "TIMEOUT", "boom", Guid.NewGuid()));

        var answer = attempt.StudentAnswers.Single();
        Assert.Equal(GradingStatuses.AiSuggested, answer.GradingStatus);
        Assert.Equal(3m, answer.AiSuggestedScore);
        Assert.Equal(PreviousAiJson, answer.AiFeedbackJson);
    }

    [Fact]
    public void Mark_KeepsTeacherTypedAndConfirmedScores()
    {
        var (typed, typedId) = Attempt(answer => { answer.Score = 4m; answer.GradedBy = GradedByTypes.TeacherManual; answer.GradingStatus = GradingStatuses.Ungraded; });
        var (confirmed, confirmedId) = Attempt(answer => answer.GradingStatus = GradingStatuses.TeacherConfirmed);

        Assert.False(EssayAiFailure.Mark(typed, typedId, "X", "x", null));
        Assert.False(EssayAiFailure.Mark(confirmed, confirmedId, "X", "x", null));

        Assert.Equal(GradingStatuses.Ungraded, typed.StudentAnswers.Single().GradingStatus);
        Assert.Equal(GradingStatuses.TeacherConfirmed, confirmed.StudentAnswers.Single().GradingStatus);
    }

    [Fact]
    public void Mark_MarksUngradedOrMissingAnswerFailed()
    {
        var (attempt, questionId) = Attempt(_ => { });
        var missingQuestionId = Guid.NewGuid();

        Assert.True(EssayAiFailure.Mark(attempt, questionId, "TIMEOUT", "boom", null));
        Assert.True(EssayAiFailure.Mark(attempt, missingQuestionId, "TIMEOUT", "boom", null));

        Assert.All(attempt.StudentAnswers, answer =>
        {
            Assert.Equal(GradingStatuses.AiFailed, answer.GradingStatus);
            Assert.Contains("TIMEOUT", answer.AiFeedbackJson);
        });
        Assert.Equal(attempt.AttemptId, attempt.StudentAnswers.Single(a => a.QuestionId == missingQuestionId).AttemptId);
    }

    [Fact]
    public async Task SubmissionCompleted_InvalidQuestionResult_FailsOnlyThatQuestion()
    {
        var fixture = new Fixture(questionCount: 3);
        fixture.Questions[1].QuestionType = "essay"; // lower case must still count as an essay
        var evt = new SubmissionGradingCompletedEvent(
            EventId: Guid.NewGuid(), JobId: Guid.NewGuid(), SubmissionId: fixture.Attempt.AttemptId, StudentId: null,
            TotalScore: 0, TotalMaxScore: 0, OverallFeedback: null,
            GradedQuestions:
            [
                Graded(fixture.Questions[0].QuestionId, 8m, breakdown: null),
                // awarded_score > max_score: EssayStepMapping rejects it.
                Graded(fixture.Questions[1].QuestionId, 5m, "[{\"step_index\":1,\"deduction\":0,\"awarded_score\":5,\"max_score\":2}]")
            ],
            FailedQuestions: [new SubmissionFailedQuestionItem(fixture.Questions[2].QuestionId, "TimeoutError", "LLM timed out")]);

        await fixture.Service.HandleSubmissionGradingCompletedEventAsync(evt);

        Assert.Equal(GradingStatuses.AiSuggested, fixture.Answer(0).GradingStatus);
        Assert.Equal(8m, fixture.Answer(0).AiSuggestedScore);
        Assert.Equal(GradingStatuses.AiFailed, fixture.Answer(1).GradingStatus);
        Assert.Contains(EssayAiFailure.InvalidAiResultCode, fixture.Answer(1).AiFeedbackJson);
        Assert.Equal(GradingStatuses.AiFailed, fixture.Answer(2).GradingStatus);
        Assert.Contains("TimeoutError", fixture.Answer(2).AiFeedbackJson);
        fixture.Transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        fixture.Transaction.Verify(t => t.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SingleCompleted_InvalidResult_MarksFailedInsteadOfThrowing()
    {
        var fixture = new Fixture(questionCount: 1);
        var evt = new EssayGradingCompletedEvent(1, Guid.NewGuid(), Guid.NewGuid(), fixture.Attempt.AttemptId,
            fixture.Questions[0].QuestionId, 5m, "fb",
            "[{\"step_index\":1,\"deduction\":0,\"awarded_score\":5,\"max_score\":2}]", null, DateTime.UtcNow);

        await fixture.Service.HandleCompletedEventAsync(evt);

        Assert.Equal(GradingStatuses.AiFailed, fixture.Answer(0).GradingStatus);
        fixture.Transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubmissionFailed_TouchesOnlyJobQuestions_AndKeepsPreviousAiResult()
    {
        var fixture = new Fixture(questionCount: 3);
        var jobId = Guid.NewGuid();
        fixture.Answer(0).AiSuggestedScore = 6m;
        fixture.Answer(0).AiFeedbackJson = PreviousAiJson;
        fixture.Answer(0).GradingStatus = GradingStatuses.AiSuggested;
        // Question 3 was not sent (no rubric / unreadable): it must keep its state.
        fixture.Outbox.Setup(o => o.GetByAggregateAsync("EssayGradingRequested", fixture.Attempt.AttemptId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutboxMessage
            {
                Payload = JsonSerializer.Serialize(new
                {
                    job_id = jobId,
                    questions = new[]
                    {
                        new { question_id = fixture.Questions[0].QuestionId.ToString() },
                        new { question_id = fixture.Questions[1].QuestionId.ToString() }
                    }
                })
            });

        await fixture.Service.HandleSubmissionGradingFailedEventAsync(new SubmissionGradingFailedEvent(
            1, Guid.NewGuid(), jobId, fixture.Attempt.AttemptId, null, "TIMEOUT", "boom", DateTime.UtcNow));

        Assert.Equal(GradingStatuses.AiSuggested, fixture.Answer(0).GradingStatus);
        Assert.Equal(PreviousAiJson, fixture.Answer(0).AiFeedbackJson);
        Assert.Equal(GradingStatuses.AiFailed, fixture.Answer(1).GradingStatus);
        Assert.Equal(GradingStatuses.Ungraded, fixture.Answer(2).GradingStatus);
    }

    private static SubmissionGradedQuestionItem Graded(Guid questionId, decimal score, string? breakdown) =>
        new(questionId, score, score, 10m, 10m, "ok", breakdown, null, null, null, null);

    private static (AssignmentAttempt Attempt, Guid QuestionId) Attempt(Action<StudentAnswer> configure)
    {
        var questionId = Guid.NewGuid();
        var attempt = new AssignmentAttempt { AttemptId = Guid.NewGuid(), StudentAnswers = new List<StudentAnswer>() };
        var answer = new StudentAnswer { AnswerId = Guid.NewGuid(), AttemptId = attempt.AttemptId, QuestionId = questionId, AnswerText = "work" };
        configure(answer);
        attempt.StudentAnswers.Add(answer);
        return (attempt, questionId);
    }

    private sealed class Fixture
    {
        public readonly List<AssignmentQuestion> Questions;
        public readonly AssignmentAttempt Attempt;
        public readonly Mock<IApplicationTransaction> Transaction = new();
        public readonly Mock<IOutboxRepository> Outbox = new();
        public readonly EssayGradingEventService Service;

        public Fixture(int questionCount)
        {
            Questions = Enumerable.Range(0, questionCount)
                .Select(i => new AssignmentQuestion { QuestionId = Guid.NewGuid(), QuestionType = "ESSAY", Score = 10m, OrderIndex = i })
                .ToList();
            var assignment = new Assignment { AssignmentId = Guid.NewGuid(), Questions = Questions };
            Attempt = new AssignmentAttempt
            {
                AttemptId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId, Assignment = assignment, Status = "Submitted",
                StudentAnswers = Questions.Select(q => new StudentAnswer
                {
                    AnswerId = Guid.NewGuid(), QuestionId = q.QuestionId, AnswerText = "work"
                }).ToList()
            };
            foreach (var answer in Attempt.StudentAnswers) answer.AttemptId = Attempt.AttemptId;

            var repository = new Mock<IAssignmentRepository>();
            repository.Setup(r => r.GetAttemptByIdAsync(Attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Attempt);
            var processed = new Mock<IProcessedEventRepository>();
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Transaction.Object);

            Service = new EssayGradingEventService(repository.Object, new Mock<IExamImportJobRepository>().Object,
                Outbox.Object, processed.Object, new Mock<INotificationRealtimePublisher>().Object, unitOfWork.Object,
                NullLogger<EssayGradingEventService>.Instance);
        }

        public StudentAnswer Answer(int index) => Attempt.StudentAnswers.Single(a => a.QuestionId == Questions[index].QuestionId);
    }
}
