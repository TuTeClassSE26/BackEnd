using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.ExamImports;
using TuteClass.API.Controllers;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class ExamImportControllerTests
{
    private readonly Mock<IExamImportService> _examImportServiceMock = new();
    private readonly Mock<IExamImportReviewService> _examImportReviewServiceMock = new();
    private readonly Mock<IExamPublishService> _examPublishServiceMock = new();
    private readonly ExamImportController _controller;

    public ExamImportControllerTests()
    {
        _controller = new ExamImportController(
            _examImportServiceMock.Object,
            _examImportReviewServiceMock.Object,
            _examPublishServiceMock.Object);
    }

    [Fact]
    public void ExamImportController_HasAuthorizeTeacherAttribute()
    {
        var authAttributes = typeof(ExamImportController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        authAttributes.Should().NotBeEmpty();
        authAttributes.Should().Contain(a => a.Roles == RoleNames.Teacher);
    }

    [Fact]
    public async Task UploadExamImport_ValidRequest_CallsServiceAndReturnsOk()
    {
        // Arrange
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var formFileMock = new Mock<IFormFile>();
        var stream = new MemoryStream("%PDF-"u8.ToArray());

        formFileMock.Setup(f => f.OpenReadStream()).Returns(stream);
        formFileMock.Setup(f => f.FileName).Returns("test.pdf");
        formFileMock.Setup(f => f.ContentType).Returns("application/pdf");
        formFileMock.Setup(f => f.Length).Returns(stream.Length);

        var jobId = Guid.NewGuid();

        var request = new ExamImportUploadRequest(
            File: formFileMock.Object,
            ExamName: "Đề kiểm tra 1 tiết",
            SubjectId: subjectId,
            GradeId: "Grade10",
            SessionId: sessionId);

        _examImportServiceMock
            .Setup(s => s.UploadExamImportAsync(It.IsAny<UploadExamImportInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportUploadResultDto(
                JobId: jobId,
                ExamName: "Đề kiểm tra 1 tiết",
                SubjectId: subjectId,
                GradeId: "Grade10",
                SessionId: sessionId,
                FileName: "test.pdf",
                FileSizeBytes: stream.Length,
                ContentType: "application/pdf",
                Status: "QUEUED",
                Progress: 10,
                OriginalBucket: "my-bucket",
                OriginalKey: $"imports/{jobId}/original/source.pdf"));

        var expectedLength = stream.Length;

        // Act
        var actionResult = await _controller.UploadExamImport(request, CancellationToken.None);

        // Assert
        var okResult = actionResult.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<ExamImportUploadResponse>().Subject;

        response.JobId.Should().Be(jobId);
        response.ExamName.Should().Be("Đề kiểm tra 1 tiết");
        response.SubjectId.Should().Be(subjectId);
        response.GradeId.Should().Be("Grade10");
        response.SessionId.Should().Be(sessionId);
        response.FileName.Should().Be("test.pdf");
        response.FileSizeBytes.Should().Be(expectedLength);
        response.ContentType.Should().Be("application/pdf");
        response.Status.Should().Be("QUEUED");
        response.Progress.Should().Be(10);
        response.OriginalBucket.Should().Be("my-bucket");
        response.OriginalKey.Should().Be($"imports/{jobId}/original/source.pdf");
    }

    [Fact]
    public async Task UploadExamImport_NullFile_ThrowsBadRequestEmptyExamFile()
    {
        var request = new ExamImportUploadRequest(
            File: null,
            ExamName: "Đề kiểm tra",
            SubjectId: Guid.NewGuid(),
            GradeId: "Grade10",
            SessionId: Guid.NewGuid());

        var act = () => _controller.UploadExamImport(request, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("EMPTY_EXAM_FILE");
    }

    [Fact]
    public async Task UploadExamImport_ZeroLengthFile_ThrowsBadRequestEmptyExamFile()
    {
        var formFileMock = new Mock<IFormFile>();
        formFileMock.Setup(f => f.Length).Returns(0);

        var request = new ExamImportUploadRequest(
            File: formFileMock.Object,
            ExamName: "Đề kiểm tra",
            SubjectId: Guid.NewGuid(),
            GradeId: "Grade10",
            SessionId: Guid.NewGuid());

        var act = () => _controller.UploadExamImport(request, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("EMPTY_EXAM_FILE");
    }

    [Fact]
    public async Task GetJobStatus_ReturnsOkWithStatusResponse()
    {
        var jobId = Guid.NewGuid();
        var statusDto = new ExamImportJobStatusDto(
            JobId: jobId,
            Status: "REVIEW_REQUIRED",
            Progress: 100,
            CurrentStage: "reviewRequired",
            PreviewAvailable: true,
            CompletedAt: DateTime.UtcNow,
            Error: null);

        _examImportServiceMock
            .Setup(s => s.GetJobStatusAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(statusDto);

        var actionResult = await _controller.GetJobStatus(jobId, CancellationToken.None);

        var okResult = actionResult.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = okResult.Value.Should().BeOfType<ExamImportJobStatusResponse>().Subject;

        response.JobId.Should().Be(jobId);
        response.Status.Should().Be("REVIEW_REQUIRED");
        response.Progress.Should().Be(100);
        response.PreviewAvailable.Should().BeTrue();
        response.Error.Should().BeNull();
    }
}
