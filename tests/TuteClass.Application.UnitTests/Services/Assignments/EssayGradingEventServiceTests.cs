using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayGradingEventServiceTests
{
    [Theory]
    [InlineData(null, 8.5)]
    [InlineData("[{\"step_index\":1,\"deduction\":0.5},{\"step_index\":2,\"status\":\"failed\",\"consequential_error\":true,\"deduction\":0}]", 9.5)]
    [InlineData("[{\"step_index\":1,\"deduction\":12}]", 0)]
    [InlineData("[]", 8.5)]
    [InlineData("[{\"step_index\":7,\"deduction\":0.5,\"awarded_score\":2.5,\"max_score\":3,\"matched_method_id\":\"alternative\"}]", 9.5)]
    public async Task HandleCompletedEventAsync_ShouldSaveSuggestionWithoutFinalizing(string? breakdown, double expectedScore)
    {
        // Arrange
        var mockAssignmentRepo = new Mock<IAssignmentRepository>();
        var mockProcessedRepo = new Mock<IProcessedEventRepository>();
        var mockUnitOfWork = new Mock<IUnitOfWork>();
        var mockTransaction = new Mock<IApplicationTransaction>();

        mockUnitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockTransaction.Object);

        mockProcessedRepo.Setup(p => p.HasBeenProcessedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var attemptId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            Questions = new List<AssignmentQuestion>
            {
                new()
                {
                    QuestionId = questionId,
                    QuestionType = "ESSAY",
                    Score = 10m
                }
            }
        };

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = assignment.AssignmentId,
            Assignment = assignment,
            Status = "Submitted",
            StudentAnswers = new List<StudentAnswer>
            {
                new()
                {
                    AnswerId = Guid.NewGuid(),
                    AttemptId = attemptId,
                    QuestionId = questionId,
                    AnswerText = "My answer"
                }
            }
        };

        mockAssignmentRepo.Setup(r => r.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var mockExamImportRepo = new Mock<IExamImportJobRepository>();
        var mockRealtimePublisher = new Mock<INotificationRealtimePublisher>();

        var service = new EssayGradingEventService(
            mockAssignmentRepo.Object,
            mockExamImportRepo.Object,
            new Mock<IOutboxRepository>().Object,
            mockProcessedRepo.Object,
            mockRealtimePublisher.Object,
            mockUnitOfWork.Object,
            NullLogger<EssayGradingEventService>.Instance);

        var completedEvt = new EssayGradingCompletedEvent(
            SchemaVersion: 1,
            EventId: Guid.NewGuid(),
            JobId: Guid.NewGuid(),
            AttemptId: attemptId,
            QuestionId: questionId,
            Score: 8.5m,
            Feedback: "Good analysis.",
            RubricBreakdown: breakdown,
            StepAlignmentDetails: null,
            OccurredAt: DateTime.UtcNow);

        // Act
        await service.HandleCompletedEventAsync(completedEvt);

        // Assert
        var answer = attempt.StudentAnswers.First(a => a.QuestionId == questionId);
        Assert.Null(answer.Score);
        Assert.Equal((decimal)expectedScore, answer.AiSuggestedScore);
        Assert.Null(answer.Feedback);
        Assert.Contains("Good analysis.", answer.AiFeedbackJson);
        Assert.Equal("Submitted", attempt.Status);
        Assert.Null(attempt.Score);

        mockProcessedRepo.Verify(p => p.AddAsync(It.Is<ProcessedEvent>(e => e.EventType == "ESSAY_GRADING_COMPLETED"), It.IsAny<CancellationToken>()), Times.Once);
        mockUnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        mockTransaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
