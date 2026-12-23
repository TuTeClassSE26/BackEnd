using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.Assignments;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class ExamImportControllerReviewTests
{
    private readonly Mock<IAssignmentService> _assignmentServiceMock = new();
    private readonly ExamImportController _controller;

    public ExamImportControllerReviewTests()
    {
        _controller = new ExamImportController(_assignmentServiceMock.Object);
    }

    [Fact]
    public async Task GetReview_ReturnsOkWithReviewResponse()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        const string rubric = "{\"steps\":[{\"stepNumber\":1,\"maxScore\":1}],\"methods\":[]}";
        _assignmentServiceMock
            .Setup(r => r.GetReviewAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportReviewDto(
                JobId: jobId,
                Status: "REVIEW_REQUIRED",
                ExamName: "Đề Toán",
                SubjectId: Guid.NewGuid(),
                GradeId: "Grade10",
                SessionId: Guid.NewGuid(),
                PreviewUrl: "https://preview.url",
                PreviewReference: "preview.pdf",
                Questions:
                [
                    new ExamImportReviewQuestionDto(
                        QuestionId: Guid.NewGuid(),
                        OrderIndex: 1,
                        QuestionType: "MCQ",
                        Content: "1 + 1 = ?",
                        Score: 1.0m,
                        Explanation: null,
                        Choices: [new ExamImportReviewChoiceDto(Guid.NewGuid(), "2", true, 1)],
                        ReviewIssues: [],
                        Rubric: rubric)
                ],
                ReviewIssues: []));

        // Act
        var result = await _controller.GetReview(jobId, CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<ExamImportReviewResponse>().Subject;
        response.JobId.Should().Be(jobId);
        response.Questions.Should().HaveCount(1);
        response.Questions[0].Rubric.Should().Be(rubric);
        var json = System.Text.Json.JsonSerializer.Serialize(response, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        using var document = System.Text.Json.JsonDocument.Parse(json);
        document.RootElement.GetProperty("questions")[0].GetProperty("rubric").GetString().Should().Be(rubric);
    }

    [Fact]
    public async Task UpdateQuestion_ReturnsOkWithUpdatedQuestionResponse()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var choiceId = Guid.NewGuid();

        _assignmentServiceMock
            .Setup(r => r.UpdateQuestionAsync(jobId, questionId, It.IsAny<UpdateExamImportQuestionInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportReviewQuestionDto(
                QuestionId: questionId,
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: "Updated content",
                Score: 2.0m,
                Explanation: null,
                Choices: [new ExamImportReviewChoiceDto(choiceId, "Choice", true, 1)],
                ReviewIssues: []));

        var request = new UpdateExamImportQuestionRequest(
            Content: "Updated content",
            QuestionType: "MCQ",
            Score: 2.0m,
            OrderIndex: 1,
            Explanation: null,
            Choices: [new UpdateExamImportChoiceRequest(choiceId, "Choice", true, 1)]);

        // Act
        var result = await _controller.UpdateQuestion(jobId, questionId, request, CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<ExamImportReviewQuestionResponse>().Subject;
        response.QuestionId.Should().Be(questionId);
        response.Content.Should().Be("Updated content");
    }

    [Fact]
    public async Task RequestQuestionAiEdit_ReturnsAccepted()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        _assignmentServiceMock
            .Setup(s => s.RequestQuestionAiEditAsync(jobId, questionId, It.IsAny<RequestExamImportQuestionAiEditInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportQuestionAiEditAcceptedDto(editId, "queued"));

        var result = await _controller.RequestQuestionAiEdit(
            jobId,
            questionId,
            new RequestExamImportQuestionAiEditRequest(
                Prompt: "Rút gọn đề",
                Content: "Câu hỏi",
                QuestionType: "MCQ",
                Explanation: null,
                Choices: [new UpdateExamImportChoiceRequest(Guid.NewGuid(), "A", true, 1)]),
            CancellationToken.None);

        var accepted = result.Result.Should().BeOfType<AcceptedResult>().Subject;
        accepted.StatusCode.Should().Be(202);
        var response = accepted.Value.Should().BeOfType<ExamImportQuestionAiEditAcceptedResponse>().Subject;
        response.EditId.Should().Be(editId);
        response.Status.Should().Be("queued");
    }

    [Fact]
    public async Task GetQuestionAiEdit_ReturnsOk()
    {
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        _assignmentServiceMock
            .Setup(s => s.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportQuestionAiEditDto(editId, jobId, questionId, "queued", null, null, null));

        var result = await _controller.GetQuestionAiEdit(jobId, editId, CancellationToken.None);

        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<ExamImportQuestionAiEditResponse>().Subject;
        response.Status.Should().Be("queued");
        response.ProposedQuestion.Should().BeNull();
    }

    /// <summary>The client needs both flags to draw the figure of an applied AI edit.</summary>
    [Fact]
    public async Task GetQuestionAiEdit_ReturnsTheFigureRequest()
    {
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        const string figure = "Cho tam giác ABC vuông tại A có AB = 6 cm, AC = 8 cm.";
        _assignmentServiceMock
            .Setup(s => s.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportQuestionAiEditDto(editId, jobId, Guid.NewGuid(), "completed", null, null, null,
                NeedsVisual: true, FigureSource: figure));

        var result = await _controller.GetQuestionAiEdit(jobId, editId, CancellationToken.None);

        var response = result.Result.Should().BeOfType<OkObjectResult>().Subject.Value
            .Should().BeOfType<ExamImportQuestionAiEditResponse>().Subject;
        response.NeedsVisual.Should().BeTrue();
        response.FigureSource.Should().Be(figure);
    }

    [Fact]
    public async Task VerifyImport_ReturnsOkWithStatusResponse()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        _assignmentServiceMock
            .Setup(r => r.VerifyImportAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportJobStatusDto(
                JobId: jobId,
                Status: "VERIFIED",
                Progress: 100,
                CurrentStage: "verified",
                PreviewAvailable: true,
                CompletedAt: DateTime.UtcNow,
                Error: null));

        // Act
        var result = await _controller.VerifyImport(jobId, CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<ExamImportJobStatusResponse>().Subject;
        response.Status.Should().Be("VERIFIED");
    }

    [Fact]
    public async Task PublishExam_ReturnsOkWithPublishedExamResponse()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        _assignmentServiceMock
            .Setup(p => p.PublishExamAsync(
                jobId,
                It.IsAny<PublishExamInput>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublishedExamResultDto(
                JobId: jobId,
                ExamId: examId,
                ExamName: "Đề thi chính thức",
                ClassId: classId,
                SessionId: sessionId,
                Deadline: DateTime.UtcNow.AddDays(1),
                DurationMinutes: 45,
                QuestionCount: 20,
                TotalScore: 10.0m,
                Status: AssignmentStatuses.Published,
                PublishedAt: DateTime.UtcNow));

        var request = new PublishExamRequest(
            SessionId: sessionId,
            Deadline: DateTime.UtcNow.AddDays(1),
            DurationMinutes: 45);

        // Act
        var result = await _controller.PublishExam(jobId, request, CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<PublishedExamResponse>().Subject;
        response.JobId.Should().Be(jobId);
        response.ExamId.Should().Be(examId);
        response.Status.Should().Be(AssignmentStatuses.Published);
        response.Deadline.Should().NotBe(default);
        response.DurationMinutes.Should().Be(45);
    }
}
