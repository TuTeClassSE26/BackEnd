using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.Assignments;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Materials;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class StudentExamsControllerTests
{
    private readonly Mock<IAssignmentService> _studentExamServiceMock = new();
    private readonly StudentExamsController _controller;

    public StudentExamsControllerTests()
    {
        _controller = new StudentExamsController(_studentExamServiceMock.Object, new Mock<IMaterialService>().Object);
    }

    [Fact]
    public void StudentExamsController_HasAuthorizeStudentAttribute()
    {
        var authAttributes = typeof(StudentExamsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        authAttributes.Should().NotBeEmpty();
        authAttributes.Should().Contain(a => a.Roles == RoleNames.Student);
    }

    [Fact]
    public async Task GetPublishedExams_ReturnsOkWithSummaries()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        _studentExamServiceMock
            .Setup(s => s.GetPublishedExamsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new StudentExamSummaryDto(
                    ExamId: examId,
                    Name: "Toán",
                    Description: "Đề 1",
                    ClassName: "10A",
                    SubjectName: "Toán",
                    QuestionCount: 20,
                    DurationMinutes: 45,
                    TotalScore: 10.0m,
                    AvailableFrom: DateTime.UtcNow,
                    AvailableUntil: null,
                    AttemptStatus: "NotStarted",
                    LatestAttemptId: null,
                    ClassId: classId)
            ]);

        // Act
        var result = await _controller.GetPublishedExams(CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeAssignableTo<IReadOnlyList<StudentExamSummaryResponse>>().Subject;
        response.Should().HaveCount(1);
        response[0].ExamId.Should().Be(examId);
        response[0].ClassId.Should().Be(classId);
    }

    [Fact]
    public async Task GetPublishedExams_WithClassId_ForwardsFilterToService()
    {
        var classId = Guid.NewGuid();
        _studentExamServiceMock
            .Setup(service => service.GetPublishedExamsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _controller.GetPublishedExams(CancellationToken.None, classId);

        result.Result.Should().BeOfType<OkObjectResult>();
        _studentExamServiceMock.Verify(
            service => service.GetPublishedExamsAsync(classId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task StartAttempt_ReturnsOkWithAttemptStartResponse()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        _studentExamServiceMock
            .Setup(s => s.StartAttemptAsync(examId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentAttemptStartDto(
                AttemptId: attemptId,
                ExamId: examId,
                ExamName: "Toán",
                StartedAt: now,
                ExpiresAt: now.AddMinutes(45),
                DurationMinutes: 45,
                Status: AttemptStatuses.InProgress));

        // Act
        var result = await _controller.StartAttempt(examId, CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<StudentAttemptStartResponse>().Subject;
        response.AttemptId.Should().Be(attemptId);
        response.Status.Should().Be(AttemptStatuses.InProgress);
    }

    [Fact]
    public async Task SaveAnswer_ReturnsOk()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var choiceId = Guid.NewGuid();

        var request = new SaveStudentAnswerRequest(choiceId, null);

        // Act
        var result = await _controller.SaveAnswer(attemptId, questionId, request, CancellationToken.None);

        // Assert
        result.Should().BeOfType<OkObjectResult>();
        _studentExamServiceMock.Verify(s => s.SaveAnswerAsync(attemptId, questionId, It.Is<SaveStudentAnswerInput>(i => i.SelectedOptionId == choiceId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubmitAttempt_ReturnsOkWithResultResponse()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();

        _studentExamServiceMock
            .Setup(s => s.SubmitAttemptAsync(attemptId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentAttemptResultDto(
                AttemptId: attemptId,
                ExamId: examId,
                ExamTitle: "Đại số",
                Status: AttemptStatuses.Graded,
                Score: 9.5m,
                TotalScore: 10.0m,
                CorrectCount: 19,
                WrongCount: 1,
                UnansweredCount: 0,
                TotalQuestions: 20,
                StartedAt: DateTime.UtcNow.AddMinutes(-30),
                SubmittedAt: DateTime.UtcNow,
                DurationSeconds: 1800));

        // Act
        var result = await _controller.SubmitAttempt(attemptId, CancellationToken.None);

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<StudentAttemptResultResponse>().Subject;
        response.AttemptId.Should().Be(attemptId);
        response.Score.Should().Be(9.5m);
        response.Status.Should().Be(AttemptStatuses.Graded);
    }
}
