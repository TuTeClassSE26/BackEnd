using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models.AiContracts;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.ExamImports;

public sealed class ExamImportEventServiceTests
{
    private readonly Mock<IExamImportJobRepository> _jobRepositoryMock = new();
    private readonly Mock<IProcessedEventRepository> _processedEventRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IApplicationTransaction> _transactionMock = new();
    private readonly Mock<ILogger<ExamImportEventService>> _loggerMock = new();

    private readonly ExamImportEventService _service;

    public ExamImportEventServiceTests()
    {
        _unitOfWorkMock
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_transactionMock.Object);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _service = new ExamImportEventService(
            _jobRepositoryMock.Object,
            _processedEventRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task HandleProgressEvent_ValidEvent_UpdatesJobAndRecordsProcessedEvent()
    {
        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            Status = ExamImportStatus.Queued,
            Progress = 10,
            CurrentStage = "Queued"
        };

        _processedEventRepositoryMock
            .Setup(p => p.HasBeenProcessedAsync("evt-progress-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _jobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var evt = new ExamImportProgressEvent(
            EventId: "evt-progress-1",
            JobId: jobId,
            Progress: 45,
            CurrentStage: "OCR_PARSING",
            Timestamp: DateTime.UtcNow);

        await _service.HandleProgressEventAsync(evt);

        job.Status.Should().Be(ExamImportStatus.Processing);
        job.Progress.Should().Be(45);
        job.CurrentStage.Should().Be("OCR_PARSING");

        _processedEventRepositoryMock.Verify(
            p => p.AddAsync(It.Is<ProcessedEvent>(e => e.EventId == "evt-progress-1" && e.JobId == jobId), It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleProgressEvent_DoesNotDecreaseProgress()
    {
        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            Status = ExamImportStatus.Processing,
            Progress = 60,
            CurrentStage = "PARSING"
        };

        _processedEventRepositoryMock
            .Setup(p => p.HasBeenProcessedAsync("evt-progress-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _jobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var evt = new ExamImportProgressEvent(
            EventId: "evt-progress-2",
            JobId: jobId,
            Progress: 30, // Lower progress from out-of-order event
            CurrentStage: "EARLIER_STAGE",
            Timestamp: DateTime.UtcNow);

        await _service.HandleProgressEventAsync(evt);

        job.Progress.Should().Be(60); // Progress preserved
    }

    [Fact]
    public async Task HandleProgressEvent_DuplicateEventId_IsIgnored()
    {
        _processedEventRepositoryMock
            .Setup(p => p.HasBeenProcessedAsync("evt-duplicate", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var evt = new ExamImportProgressEvent(
            EventId: "evt-duplicate",
            JobId: Guid.NewGuid(),
            Progress: 50,
            CurrentStage: "PARSING",
            Timestamp: DateTime.UtcNow);

        await _service.HandleProgressEventAsync(evt);

        _jobRepositoryMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleCompletedEvent_ValidEvent_TransitionsToReviewRequired()
    {
        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            Status = ExamImportStatus.Processing,
            Progress = 80,
            CurrentStage = "Processing"
        };

        _processedEventRepositoryMock
            .Setup(p => p.HasBeenProcessedAsync("evt-comp-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _jobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var evt = new ExamImportCompletedEvent(
            EventId: "evt-comp-1",
            JobId: jobId,
            PreviewBucket: "exam-bucket",
            PreviewKey: $"imports/{jobId}/preview/preview.pdf",
            ResultBucket: "exam-bucket",
            ResultKey: $"imports/{jobId}/result/result.json",
            Progress: 100,
            Timestamp: DateTime.UtcNow);

        await _service.HandleCompletedEventAsync(evt);

        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.Progress.Should().Be(100);
        job.CurrentStage.Should().Be("ReviewRequired");
        job.PreviewBucket.Should().Be("exam-bucket");
        job.PreviewKey.Should().Be($"imports/{jobId}/preview/preview.pdf");
        job.ResultBucket.Should().Be("exam-bucket");
        job.ResultKey.Should().Be($"imports/{jobId}/result/result.json");
        job.CompletedAt.Should().NotBeNull();

        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleCompletedEvent_DuplicateEventId_IsIgnored()
    {
        _processedEventRepositoryMock
            .Setup(p => p.HasBeenProcessedAsync("evt-comp-dup", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var evt = new ExamImportCompletedEvent(
            EventId: "evt-comp-dup",
            JobId: Guid.NewGuid(),
            PreviewBucket: "b",
            PreviewKey: "k",
            ResultBucket: "b",
            ResultKey: "k",
            Progress: 100,
            Timestamp: DateTime.UtcNow);

        await _service.HandleCompletedEventAsync(evt);

        _jobRepositoryMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleFailedEvent_ValidEvent_SetsFailedStatusAndSanitizesErrorMessage()
    {
        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            Status = ExamImportStatus.Processing,
            Progress = 40
        };

        _processedEventRepositoryMock
            .Setup(p => p.HasBeenProcessedAsync("evt-fail-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _jobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var rawError = "OCR extraction failed at Service.Extract() in C:\\App\\Extract.cs:line 45 with token=secret123";

        var evt = new ExamImportFailedEvent(
            EventId: "evt-fail-1",
            JobId: jobId,
            ErrorCode: "AI_OCR_ERROR",
            ErrorMessage: rawError,
            Timestamp: DateTime.UtcNow);

        await _service.HandleFailedEventAsync(evt);

        job.Status.Should().Be(ExamImportStatus.Failed);
        job.ErrorCode.Should().Be("AI_OCR_ERROR");
        job.ErrorMessage.Should().NotContain("secret123");
        job.ErrorMessage.Should().NotContain("C:\\App\\Extract.cs:line 45");
        job.CompletedAt.Should().NotBeNull();

        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
