using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.ExamImports;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class ExamImportControllerDraftsTests
{
    private readonly Mock<IExamImportService> _examImportServiceMock = new();
    private readonly Mock<IExamImportReviewService> _reviewServiceMock = new();
    private readonly Mock<IExamPublishService> _publishServiceMock = new();
    private readonly ExamImportController _controller;

    public ExamImportControllerDraftsTests()
    {
        _controller = new ExamImportController(
            _examImportServiceMock.Object,
            _reviewServiceMock.Object,
            _publishServiceMock.Object);
    }

    [Fact]
    public async Task GetDraftsByClass_ReturnsOkWithMappedDrafts()
    {
        var classId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var createdAt = DateTime.UtcNow.AddHours(-1);

        _examImportServiceMock
            .Setup(service => service.GetDraftsByClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ExamImportDraftListItemDto(
                    JobId: jobId,
                    ClassId: classId,
                    SessionId: sessionId,
                    ExamName: "Kiểm tra chương 3",
                    Status: nameof(ExamImportStatus.ReviewRequired),
                    CreatedAt: createdAt,
                    Session: new ExamImportDraftSessionDto(
                        SessionId: sessionId,
                        StartDateTime: DateTime.UtcNow.AddDays(1),
                        EndDateTime: DateTime.UtcNow.AddDays(1).AddHours(1),
                        Status: SessionStatus.Scheduled.ToString(),
                        Lesson: null))
            ]);

        var result = await _controller.GetDraftsByClass(classId, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var payload = ok.Value.Should().BeAssignableTo<IReadOnlyList<ExamImportDraftListItemResponse>>().Subject;
        payload.Should().ContainSingle();
        payload[0].JobId.Should().Be(jobId);
        payload[0].Status.Should().Be("ReviewRequired");
        payload[0].Session.Should().NotBeNull();
        payload[0].Session!.Lesson.Should().BeNull();
    }
}
