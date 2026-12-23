using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayGradingContractRegressionTests
{
    private readonly Mock<IAssignmentRepository> assignments = new();
    private readonly Mock<IOutboxRepository> outbox = new();
    private readonly Mock<IProcessedEventRepository> processed = new();
    private readonly Mock<INotificationRealtimePublisher> realtime = new();
    private readonly Mock<IUnitOfWork> work = new();
    private readonly EssayGradingEventService service;
    private readonly Assignment assignment = new();
    private readonly AssignmentQuestion question = new() { QuestionType = "ESSAY", Content = "Problem", Score = 10m };
    private readonly AssignmentAttempt attempt;
    public EssayGradingContractRegressionTests()
    {
        assignment.Questions.Add(question);
        attempt = new AssignmentAttempt { Assignment = assignment, AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Submitted };
        assignments.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(attempt);
        assignments.Setup(x => x.GetAssignmentByIdAsync(assignment.AssignmentId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        work.Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Mock<IApplicationTransaction>().Object);
        service = new(assignments.Object, new Mock<IExamImportJobRepository>().Object, outbox.Object, processed.Object, realtime.Object,
            work.Object, NullLogger<EssayGradingEventService>.Instance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completion_UpdatesSuggestionButPreservesTeacherDecision(bool batch)
    {
        var answer = new StudentAnswer { QuestionId = question.QuestionId, Score = 4m, Feedback = "Teacher", GradingStatus = GradingStatuses.TeacherConfirmed };
        attempt.StudentAnswers.Add(answer);
        if (batch)
            await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, null, 9m, 10m, null,
                [new(question.QuestionId, 9m, 9m, 10m, 10m, "AI", null, null, "needs_review", [], [])]));
        else
            await service.HandleCompletedEventAsync(new(1, Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, question.QuestionId, 9m, "AI", null, null, DateTime.UtcNow));
        Assert.Equal(4m, answer.Score); Assert.Equal("Teacher", answer.Feedback);
        Assert.Equal(9m, answer.AiSuggestedScore); Assert.Equal(GradingStatuses.TeacherConfirmed, answer.GradingStatus);
        Assert.Equal(AttemptStatuses.Submitted, attempt.Status);
        realtime.Verify(x => x.PublishEssayGradingChangedAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
        realtime.Verify(x => x.PublishRubricBatchCompletedAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0.5, 9.5)]
    [InlineData(12, 0)]
    public async Task SubmissionCompletion_RecalculatesDespiteConflictingAiScore(double deduction, double expected)
    {
        await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, null, 8m, 100m, null,
            [new(question.QuestionId, 8m, 8m, 100m, 100m, "AI", null, null, null, [],
                [new(1, null, "failed", true, false, (decimal)deduction, null, null, null, null),
                 new(2, null, "failed", false, true, 0m, null, null, null, null)])]));
        Assert.Equal((decimal)expected, attempt.StudentAnswers.Single().AiSuggestedScore);
    }

    [Fact]
    public async Task SubmissionCompletion_RejectsNegativeDeductionsWithoutSavingAScore()
    {
        // An invalid AI result must not become a suggestion, nor poison the message (retry -> DLQ, nothing recorded):
        // the question is marked AI_FAILED and the event is consumed.
        await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, null, 8m, 10m, null,
            [new(question.QuestionId, 8m, 8m, 10m, 10m, "AI", "[{\"step_index\":1,\"deduction\":-0.5}]", null, null, [], null)]));
        var answer = Assert.Single(attempt.StudentAnswers);
        Assert.Equal(TuteClass.Domain.Enums.GradingStatuses.AiFailed, answer.GradingStatus);
        Assert.Null(answer.AiSuggestedScore);
        work.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SingleCompletion_PreservesCamelCaseAllocationAndMethodIdentity()
    {
        await service.HandleCompletedEventAsync(new(1, Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId,
            question.QuestionId, 3m, "AI", null,
            "{\"step_evaluations\":[{\"stepIndex\":7,\"status\":\"passed\",\"deduction\":0,\"awardedScore\":10,\"maxScore\":10,\"matchedKeyStepId\":\"checkpoint_7\",\"matchedMethodId\":\"method_b\",\"stepName\":\"Apply formula\"}]}", DateTime.UtcNow));
        var answer = attempt.StudentAnswers.Single();
        Assert.Equal(10m, answer.AiSuggestedScore);
        using var json = JsonDocument.Parse(answer.AiFeedbackJson!);
        var step = json.RootElement.GetProperty("step_evaluations")[0];
        Assert.Equal(7, step.GetProperty("stepNumber").GetInt32());
        Assert.Equal(10m, step.GetProperty("awardedScore").GetDecimal());
        Assert.Equal("method_b", step.GetProperty("matchedMethodId").GetString());
        Assert.Equal("Apply formula", step.GetProperty("stepName").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BatchCompletion_PreservesStepName(bool breakdown)
    {
        await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId,
            null, 10m, 10m, null, [new(question.QuestionId, 10m, 10m, 10m, 10m, "AI",
                breakdown ? "[{\"step_index\":4,\"status\":\"passed\",\"deduction\":0,\"step_name\":\"Alternative operation\"}]" : null,
                null, null, [], breakdown ? null : [new(4, null, "passed", false, false, 0m, null, null, null, null, StepName: "Alternative operation")])]));
        using var json = JsonDocument.Parse(attempt.StudentAnswers.Single().AiFeedbackJson!);
        Assert.Equal("Alternative operation", json.RootElement.GetProperty("step_evaluations")[0].GetProperty("stepName").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completion_PersistsReviewWarningAndEvidenceFromAlignment(bool batch)
    {
        const string alignment = """
            {"suggestedScore":6.68,"maxPossibleScore":10,"reviewStatus":"MEDIUM_RISK_REVIEW_RECOMMENDED",
            "teacherReviewReasons":["C?n gi?o vi?n ki?m tra"],"isAutoGeneratedRubric":true,
            "warningMessage":"Barem t?m th?i","overallFeedback":"Nh?n x?t t?ng th?",
            "detectedAlternativeMethod":true,"referenceId":"M01",
            "stepEvaluations":[{"stepIndex":5,"status":"LOGIC_ERROR","deduction":3.32,
            "awardedScore":0,"maxScore":3.32,"stepName":"M?t","evidence":"7,0",
            "confidence":1,"verifierType":"LLM_ADJUDICATOR"}]}
            """;
        if (batch)
            await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId,
                null, 6.68m, 10m, null, [new(question.QuestionId, 6.68m, 6.68m, 10m, 10m, "AI", null, alignment, null, null, null)]));
        else
            await service.HandleCompletedEventAsync(new(1, Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId,
                question.QuestionId, 6.68m, "AI", null, alignment, DateTime.UtcNow));
        var answer = attempt.StudentAnswers.Single();
        Assert.Equal(6.68m, answer.AiSuggestedScore);
        using var json = JsonDocument.Parse(answer.AiFeedbackJson!);
        var root = json.RootElement;
        Assert.Equal("MEDIUM_RISK_REVIEW_RECOMMENDED", root.GetProperty("review_status").GetString());
        Assert.Equal("C?n gi?o vi?n ki?m tra", root.GetProperty("teacher_review_reasons")[0].GetString());
        Assert.True(root.GetProperty("is_auto_generated_rubric").GetBoolean());
        Assert.Equal("Barem t?m th?i", root.GetProperty("warning_message").GetString());
        Assert.Equal("Nh?n x?t t?ng th?", root.GetProperty("feedback").GetString());
        Assert.Equal("7,0", root.GetProperty("step_evaluations")[0].GetProperty("evidence").GetString());
        Assert.Equal("M01", root.GetProperty("ai_result").GetProperty("referenceId").GetString());
    }

    [Fact]
    public async Task OldJobCompletion_DoesNotOverwriteNewerOperation()
    {
        outbox.Setup(x => x.GetByAggregateAsync("EssayGradingRequested", attempt.AttemptId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutboxMessage { Payload = JsonSerializer.Serialize(new { job_id = Guid.NewGuid() }) });
        await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, null, 9m, 10m, null,
            [new(question.QuestionId, 9m, 9m, 10m, 10m, null, null, null, null, [], [])]));
        Assert.Empty(attempt.StudentAnswers);
        // Only the "superseded" marker is saved, so the old batch's progress can still finish.
        processed.Verify(x => x.AddAsync(It.Is<ProcessedEvent>(p => p.EventType == EssayBatchJobSnapshot.SupersededEventType),
            It.IsAny<CancellationToken>()), Times.Once);
        work.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("teacher_edit")]
    [InlineData("changed_input")]
    [InlineData("changed_reference")]
    [InlineData("missing_guard")]
    public async Task RubricCompletion_AppliesOnlyMatchingUnchangedSnapshot(string scenario)
    {
        var id = Guid.NewGuid();
        var original = JsonSerializer.Serialize(new RubricDto(id, assignment.AssignmentId, question.QuestionId, true, null,
            [new(1, "Teacher", 10m)], 10m, DateTime.UtcNow));
        question.Rubric = original;
        var batch = Guid.NewGuid();
        if (scenario != "missing_guard")
            outbox.Setup(x => x.GetByAggregateAsync("RubricGenerationSnapshot", batch.ToString(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OutboxMessage { Payload = JsonSerializer.Serialize(new ScopedRubricGenerationSnapshot(null, assignment.AssignmentId,
                    [new(question.QuestionId, question.Content, question.Score, original)])) });
        if (scenario == "teacher_edit") question.Rubric = original.Replace("Teacher", "Edited");
        if (scenario == "changed_input") question.Content = "Different problem";
        if (scenario == "changed_reference") question.TeacherReferenceJson = "new reference revision";
        var before = question.Rubric;
        await service.HandleRubricBatchCompletedEventAsync(new(Guid.NewGuid(), batch, null, assignment.AssignmentId, "COMPLETED", 1, 1,
            [new(question.QuestionId.ToString(), Guid.NewGuid().ToString(), true, "Concept", "Answer", [], [],
                [new("M1", "Method", true, [new(1, "Generated", "Answer", true, 1m, 10m)])])]));
        if (scenario == "unchanged")
        {
            var result = JsonSerializer.Deserialize<RubricDto>(question.Rubric!, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            Assert.Equal(id, result.RubricId); Assert.False(result.IsOfficial);
            Assert.Equal("Generated", result.Steps.Single().Description);
        }
        else Assert.Equal(before, question.Rubric);
        realtime.Verify(x => x.PublishRubricBatchCompletedAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
        realtime.Verify(x => x.PublishEssayGradingChangedAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RubricCompletion_ReplacesSkeletonWithInvalidRubricId()
    {
        var skeleton = "{\"rubricId\":\"\",\"steps\":[],\"totalScore\":0}";
        question.Rubric = skeleton;
        var batch = Guid.NewGuid();
        outbox.Setup(x => x.GetByAggregateAsync("RubricGenerationSnapshot", batch.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutboxMessage { Payload = JsonSerializer.Serialize(new ScopedRubricGenerationSnapshot(null, assignment.AssignmentId,
                [new(question.QuestionId, question.Content, question.Score, skeleton)])) });
        await service.HandleRubricBatchCompletedEventAsync(new(Guid.NewGuid(), batch, null, assignment.AssignmentId, "COMPLETED", 1, 1,
            [new(question.QuestionId.ToString(), Guid.NewGuid().ToString(), true, "Concept", "Answer", [], [],
                [new("M1", "Method", true, [new(1, "Generated", "Answer", true, 1m, 10m)])])]));
        var result = JsonSerializer.Deserialize<RubricDto>(question.Rubric!, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.NotEqual(Guid.Empty, result.RubricId);
        realtime.Verify(x => x.PublishRubricBatchCompletedAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubmissionFailure_SavesFailureAndPublishesScopedSignalWithoutFinalizing()
    {
        var answer = new StudentAnswer { QuestionId = question.QuestionId, Question = question };
        attempt.StudentAnswers.Add(answer);
        var job = Guid.NewGuid();
        EssayBatchJobTracker.Register(job, assignment.AssignmentId, new() { [attempt.AttemptId] = [question.QuestionId] });
        await service.HandleSubmissionGradingFailedEventAsync(new(1, Guid.NewGuid(), job, attempt.AttemptId, null, "TIMEOUT", "Timeout", DateTime.UtcNow));
        Assert.Equal("AI_FAILED", answer.GradingStatus);
        Assert.Equal(AttemptStatuses.Submitted, attempt.Status);
        Assert.Equal("FAILED", EssayBatchJobTracker.Get(job)!.Status);
        realtime.Verify(x => x.PublishEssayGradingChangedAsync(It.Is<object>(p => HasAssignment(p)), It.IsAny<CancellationToken>()), Times.Once);
        processed.Verify(x => x.AddAsync(It.Is<ProcessedEvent>(p => p.EventType == "SUBMISSION_GRADING_FAILED"), It.IsAny<CancellationToken>()), Times.Once);
    }
    private bool HasAssignment(object payload) => JsonSerializer.Serialize(payload).Contains(assignment.AssignmentId.ToString());

    [Fact]
    public async Task RubricCompletion_ItemWithoutSteps_KeepsExistingRubric()
    {
        var original = JsonSerializer.Serialize(new RubricDto(Guid.NewGuid(), assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Teacher", 10m)], 10m, DateTime.UtcNow));
        question.Rubric = original;
        var batch = Guid.NewGuid();
        outbox.Setup(x => x.GetByAggregateAsync("RubricGenerationSnapshot", batch.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutboxMessage { Payload = JsonSerializer.Serialize(new ScopedRubricGenerationSnapshot(null, assignment.AssignmentId,
                [new(question.QuestionId, question.Content, question.Score, original)])) });

        await service.HandleRubricBatchCompletedEventAsync(new(Guid.NewGuid(), batch, null, assignment.AssignmentId, "COMPLETED", 1, 1,
            [new(question.QuestionId.ToString(), Guid.NewGuid().ToString(), false, "Concept", "Answer", [], [],
                [new("M1", "Method", true, [])])]));

        Assert.Equal(original, question.Rubric);
        work.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completion_ForPublishedAttempt_IsIgnored(bool batch)
    {
        attempt.GradesPublishedAt = DateTime.UtcNow;
        var answer = new StudentAnswer { QuestionId = question.QuestionId, AiFeedbackJson = "{\"released\":true}",
            AiSuggestedScore = 7m, GradingStatus = GradingStatuses.AiSuggested };
        attempt.StudentAnswers.Add(answer);
        if (batch)
            await service.HandleSubmissionGradingCompletedEventAsync(new(Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, null, 2m, 10m, null,
                [new(question.QuestionId, 2m, 2m, 10m, 10m, "AI", null, null, null, [], null)]));
        else
            await service.HandleCompletedEventAsync(new(1, Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId,
                question.QuestionId, 2m, "AI", null, null, DateTime.UtcNow));

        Assert.Equal("{\"released\":true}", answer.AiFeedbackJson);
        Assert.Equal(7m, answer.AiSuggestedScore);
    }

    [Fact]
    public async Task Failure_ForPublishedAttempt_KeepsReleasedResult()
    {
        attempt.GradesPublishedAt = DateTime.UtcNow;
        var answer = new StudentAnswer { QuestionId = question.QuestionId, GradingStatus = GradingStatuses.Ungraded };
        attempt.StudentAnswers.Add(answer);
        await service.HandleSubmissionGradingFailedEventAsync(new(1, Guid.NewGuid(), Guid.NewGuid(), attempt.AttemptId, null,
            "TIMEOUT", "boom", DateTime.UtcNow));
        Assert.Equal(GradingStatuses.Ungraded, answer.GradingStatus);
    }
}
