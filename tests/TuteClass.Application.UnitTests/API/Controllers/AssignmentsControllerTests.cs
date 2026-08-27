using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.Assignments;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class AssignmentsControllerTests
{
    private readonly Mock<IAssignmentService> _assignmentServiceMock = new();
    private readonly AssignmentsController _controller;

    public AssignmentsControllerTests()
    {
        _controller = new AssignmentsController(_assignmentServiceMock.Object);
    }

    [Fact]
    public void AssignmentsController_HasAuthorizeTeacherAttribute()
    {
        var authAttributes = typeof(AssignmentsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        authAttributes.Should().NotBeEmpty();
        authAttributes.Should().Contain(attribute => attribute.Roles == RoleNames.Teacher);
    }

    [Fact]
    public async Task GetByClass_ReturnsOkWithTeacherAssignmentList()
    {
        var classId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        _assignmentServiceMock
            .Setup(service => service.GetTeacherAssignmentsByClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new TeacherAssignmentListItemDto(
                    AssignmentId: assignmentId,
                    ClassId: classId,
                    SessionId: sessionId,
                    LessonId: null,
                    Title: "Đề kiểm tra Toán",
                    AssignmentType: "Exam",
                    IsExam: true,
                    Description: "Đề thi chính thức",
                    Deadline: DateTime.UtcNow.AddDays(1),
                    DurationMinutes: 45,
                    AllowLateSubmission: false,
                    Status: AssignmentStatuses.Published,
                    SubmittedCount: 0,
                    TotalStudentCount: 23,
                    NeedsGradingCount: 0,
                    Session: new TeacherAssignmentSessionDto(
                        SessionId: sessionId,
                        StartDateTime: DateTime.UtcNow,
                        EndDateTime: DateTime.UtcNow.AddHours(2),
                        Status: SessionStatus.Scheduled.ToString(),
                        Lesson: null),
                    ImportJobId: null)
            ]);

        var result = await _controller.GetByClass(classId, CancellationToken.None);

        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeAssignableTo<IReadOnlyList<TeacherAssignmentListItemResponse>>().Subject;
        response.Should().HaveCount(1);
        response[0].AssignmentId.Should().Be(assignmentId);
        response[0].SessionId.Should().Be(sessionId);
        response[0].Status.Should().Be(AssignmentStatuses.Published);
        response[0].ImportJobId.Should().BeNull();
    }

    [Fact]
    public async Task GetByClass_MapsImportJobIdToResponse()
    {
        var classId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var importJobId = Guid.NewGuid();

        _assignmentServiceMock
            .Setup(service => service.GetTeacherAssignmentsByClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new TeacherAssignmentListItemDto(
                    AssignmentId: assignmentId,
                    ClassId: classId,
                    SessionId: null,
                    LessonId: null,
                    Title: "Nháp — Ôn tập",
                    AssignmentType: "Exam",
                    IsExam: true,
                    Description: null,
                    Deadline: null,
                    DurationMinutes: 30,
                    AllowLateSubmission: false,
                    Status: AssignmentStatuses.Draft,
                    SubmittedCount: 0,
                    TotalStudentCount: 20,
                    NeedsGradingCount: 0,
                    Session: null,
                    ImportJobId: importJobId)
            ]);

        var result = await _controller.GetByClass(classId, CancellationToken.None);

        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeAssignableTo<IReadOnlyList<TeacherAssignmentListItemResponse>>().Subject;
        response.Should().ContainSingle();
        response[0].ImportJobId.Should().Be(importJobId);
        response[0].Status.Should().Be(AssignmentStatuses.Draft);
    }
}
