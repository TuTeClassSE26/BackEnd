using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportEventServiceTests
{
    private static readonly DateTime OccurredAtUtc =
        new(2026, 8, 26, 4, 5, 6, DateTimeKind.Utc);

    private readonly Mock<IExamImportJobRepository> _jobRepositoryMock = new();
    private readonly Mock<IProcessedEventRepository> _processedEventRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IApplicationTransaction> _transactionMock = new();
    private readonly Mock<ILogger<AssignmentService>> _loggerMock = new();
    private readonly AssignmentService _service;

    public ExamImportEventServiceTests()
    {
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_transactionMock.Object);
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        _processedEventRepositoryMock
            .Setup(repository => repository.AddAsync(
                It.IsAny<ProcessedEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _transactionMock
            .Setup(transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _transactionMock
            .Setup(transaction => transaction.RollbackAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _jobRepositoryMock
            .Setup(repository => repository.GetCorrectionsByJobIdAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        _service = AssignmentServiceFactory.Create(
            Mock.Of<ICurrentUser>(),
            Mock.Of<IUserRepository>(),
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: _jobRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: Mock.Of<IObjectStorageService>(),
            storageOptions: Microsoft.Extensions.Options.Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }),
            logger: _loggerMock.Object,
            processedEventRepository: _processedEventRepositoryMock.Object);
    }

    [Fact]
    public async Task HandleProgressEvent_ValidAiV1Event_UpdatesJobAndRecordsEventAtomically()
    {
        var job = CreateJob(ExamImportStatus.Queued, progress: 10, stage: "queued");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        await _service.HandleProgressEventAsync(CreateProgressEvent(
            job,
            eventId,
            stage: "extracting",
            progressPercent: 45));

        job.Status.Should().Be(ExamImportStatus.Processing);
        job.Progress.Should().Be(45);
        job.CurrentStage.Should().Be("extracting");
        _jobRepositoryMock.Verify(repository => repository.Update(job), Times.Once);
        VerifyProcessedEvent(eventId, job.JobId, "PROGRESSED");
        VerifyCommittedOnce();
    }

    [Fact]
    public async Task HandleProgressEvent_OutOfOrderProgress_DoesNotRegressProgressOrStage()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 60, stage: "validating");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        await _service.HandleProgressEventAsync(CreateProgressEvent(
            job,
            eventId,
            stage: "extracting",
            progressPercent: 30));

        job.Progress.Should().Be(60);
        job.CurrentStage.Should().Be("validating");
        job.Status.Should().Be(ExamImportStatus.Processing);
        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        VerifyProcessedEvent(eventId, job.JobId, "PROGRESSED");
        VerifyCommittedOnce();
    }

    [Theory]
    [InlineData(ExamImportStatus.ReviewRequired)]
    [InlineData(ExamImportStatus.Verified)]
    [InlineData(ExamImportStatus.Published)]
    [InlineData(ExamImportStatus.Failed)]
    public async Task HandleProgressEvent_TerminalOrReviewState_RecordsEventWithoutChangingJob(
        ExamImportStatus status)
    {
        var job = CreateJob(status, progress: 100, stage: StatusStage(status));
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        await _service.HandleProgressEventAsync(CreateProgressEvent(
            job,
            eventId,
            stage: "savingArtifacts",
            progressPercent: 99));

        job.Status.Should().Be(status);
        job.Progress.Should().Be(100);
        job.CurrentStage.Should().Be(StatusStage(status));
        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        VerifyProcessedEvent(eventId, job.JobId, "PROGRESSED");
    }

    [Fact]
    public async Task HandleCompletedEvent_ValidAiV1Event_TransitionsToReviewRequiredWithArtifacts()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        var completedEvent = CreateCompletedEvent(
            job,
            eventId,
            preview: new ExamImportObjectStorageReference(
                Key: $"imports/{job.JobId}/preview.pdf",
                Bucket: null,
                ContentType: "application/pdf"),
            result: new ExamImportObjectStorageReference(
                Key: $"imports/{job.JobId}/result.json",
                Bucket: "artifact-bucket",
                ContentType: "application/json"));

        await _service.HandleCompletedEventAsync(completedEvent);

        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.Progress.Should().Be(100);
        job.CurrentStage.Should().Be("reviewRequired");
        job.PreviewBucket.Should().Be(job.OriginalBucket, "the AI bucket is optional in v1");
        job.PreviewKey.Should().Be($"imports/{job.JobId}/preview.pdf");
        job.ResultBucket.Should().Be("artifact-bucket");
        job.ResultKey.Should().Be($"imports/{job.JobId}/result.json");
        job.CompletedAt.Should().NotBeNull();
        _jobRepositoryMock.Verify(repository => repository.Update(job), Times.Once);
        VerifyProcessedEvent(eventId, job.JobId, "COMPLETED");
        VerifyCommittedOnce();
    }

    [Fact]
    public async Task HandleCompletedEvent_AlreadyReviewRequired_DoesNotOverwriteExistingArtifactsOrCompletionTime()
    {
        var completedAt = DateTime.UtcNow.AddMinutes(-5);
        var job = CreateJob(ExamImportStatus.ReviewRequired, progress: 100, stage: "reviewRequired");
        job.PreviewBucket = "existing-bucket";
        job.PreviewKey = "existing-preview.pdf";
        job.ResultBucket = "existing-bucket";
        job.ResultKey = "existing-result.json";
        job.CompletedAt = completedAt;
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        await _service.HandleCompletedEventAsync(CreateCompletedEvent(job, eventId));

        job.PreviewKey.Should().Be("existing-preview.pdf");
        job.ResultKey.Should().Be("existing-result.json");
        job.CompletedAt.Should().Be(completedAt);
        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        VerifyProcessedEvent(eventId, job.JobId, "COMPLETED");
    }

    [Fact]
    public async Task HandleFailedEvent_ProcessingJob_SetsControlledErrorAndRecordsEvent()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 40, stage: "extracting");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        await _service.HandleFailedEventAsync(CreateFailedEvent(
            job,
            eventId,
            errorCode: "ai ocr/error",
            errorMessage: "provider failed with token=secret123"));

        job.Status.Should().Be(ExamImportStatus.Failed);
        job.ErrorCode.Should().Be("AI_OCR_ERROR");
        job.ErrorMessage.Should().Be(ExamImportErrorSanitizer.AiFailureMessage);
        job.ErrorMessage.Should().NotContain("secret123");
        job.CompletedAt.Should().NotBeNull();
        _jobRepositoryMock.Verify(repository => repository.Update(job), Times.Once);
        VerifyProcessedEvent(eventId, job.JobId, "FAILED");
        VerifyCommittedOnce();
    }

    [Theory]
    [InlineData(ExamImportStatus.ReviewRequired)]
    [InlineData(ExamImportStatus.Verified)]
    [InlineData(ExamImportStatus.Published)]
    [InlineData(ExamImportStatus.Failed)]
    public async Task HandleFailedEvent_StaleFailure_DoesNotDowngradeReviewOrTerminalState(
        ExamImportStatus status)
    {
        var job = CreateJob(status, progress: 100, stage: StatusStage(status));
        job.ErrorCode = status == ExamImportStatus.Failed ? "FIRST_FAILURE" : null;
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);

        await _service.HandleFailedEventAsync(CreateFailedEvent(job, eventId));

        job.Status.Should().Be(status);
        job.CurrentStage.Should().Be(StatusStage(status));
        job.ErrorCode.Should().Be(status == ExamImportStatus.Failed ? "FIRST_FAILURE" : null);
        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        VerifyProcessedEvent(eventId, job.JobId, "FAILED");
    }

    [Fact]
    public async Task HandleProgressEvent_AlreadyProcessedEvent_DoesNotRepeatBusinessSideEffect()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 20, stage: "downloading");
        var eventId = Guid.NewGuid();
        _processedEventRepositoryMock
            .Setup(repository => repository.HasBeenProcessedAsync(
                eventId.ToString(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await _service.HandleProgressEventAsync(CreateProgressEvent(
            job,
            eventId,
            stage: "extracting",
            progressPercent: 45));

        job.Progress.Should().Be(20);
        job.CurrentStage.Should().Be("downloading");
        _jobRepositoryMock.Verify(repository => repository.GetByIdAsync(
            It.IsAny<Guid>(),
            It.IsAny<bool>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        _processedEventRepositoryMock.Verify(repository => repository.AddAsync(
            It.IsAny<ProcessedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.SaveChangesAsync(
            It.IsAny<CancellationToken>()), Times.Never);
        _transactionMock.Verify(transaction => transaction.CommitAsync(
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleCompletedEvent_ConcurrentDuplicateConstraint_RollsBackAndReturnsSuccessfully()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DuplicateProcessedEventException());

        var act = () => _service.HandleCompletedEventAsync(CreateCompletedEvent(job, eventId));

        await act.Should().NotThrowAsync();
        _transactionMock.Verify(transaction => transaction.RollbackAsync(
            It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(transaction => transaction.CommitAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleProgressEvent_OptimisticConcurrencyConflict_RollsBackAndPropagatesForRetry()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 20, stage: "downloading");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("stale import job"));

        var act = () => _service.HandleProgressEventAsync(CreateProgressEvent(
            job,
            eventId,
            stage: "extracting",
            progressPercent: 45));

        await act.Should().ThrowAsync<DbUpdateConcurrencyException>()
            .WithMessage("stale import job");
        _transactionMock.Verify(transaction => transaction.RollbackAsync(
            It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(transaction => transaction.CommitAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleProgressEvent_DocumentCorrelationMismatch_RejectsAndRollsBack()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 20, stage: "downloading");
        var eventId = Guid.NewGuid();
        SetupUnprocessedJob(job, eventId);
        var mismatchedEvent = CreateProgressEvent(
            job,
            eventId,
            stage: "extracting",
            progressPercent: 45) with
        {
            DocumentId = Guid.NewGuid()
        };

        var act = () => _service.HandleProgressEventAsync(mismatchedEvent);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*document ID does not match*");
        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        _processedEventRepositoryMock.Verify(repository => repository.AddAsync(
            It.IsAny<ProcessedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _transactionMock.Verify(transaction => transaction.RollbackAsync(
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleProgressEvent_UnsupportedSchema_RejectsBeforeOpeningTransaction()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 20, stage: "downloading");
        var invalidEvent = CreateProgressEvent(job, Guid.NewGuid(), "extracting", 45) with
        {
            SchemaVersion = 2
        };

        var act = () => _service.HandleProgressEventAsync(invalidEvent);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*required v1 contract fields*");
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleProgressEvent_UnknownStage_RejectsBeforeOpeningTransaction()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 20, stage: "downloading");

        var act = () => _service.HandleProgressEventAsync(CreateProgressEvent(
            job,
            Guid.NewGuid(),
            stage: "notAnAiStage",
            progressPercent: 45));

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*unknown stage*");
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleCompletedEvent_MissingArtifactKey_RejectsBeforeOpeningTransaction()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var invalidEvent = CreateCompletedEvent(job, Guid.NewGuid()) with
        {
            Preview = new ExamImportObjectStorageReference(Key: " ", Bucket: "artifact-bucket")
        };

        var act = () => _service.HandleCompletedEventAsync(invalidEvent);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*invalid artifact references*");
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleCompletedEvent_MissingIssueSummary_RejectsBeforeOpeningTransaction()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var invalidEvent = CreateCompletedEvent(job, Guid.NewGuid()) with
        {
            IssueSummary = null!
        };

        var act = () => _service.HandleCompletedEventAsync(invalidEvent);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*invalid artifact references*");
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleCompletedEvent_ArtifactFromAnotherJob_RejectsBeforeOpeningTransaction()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var invalidEvent = CreateCompletedEvent(job, Guid.NewGuid()) with
        {
            Preview = new ExamImportObjectStorageReference(
                Key: $"imports/{Guid.NewGuid()}/preview.pdf",
                Bucket: "artifact-bucket",
                ContentType: "application/pdf")
        };

        var act = () => _service.HandleCompletedEventAsync(invalidEvent);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*invalid artifact references*");
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleCompletedEvent_ArtifactWithWrongContentType_RejectsBeforeOpeningTransaction()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var invalidEvent = CreateCompletedEvent(job, Guid.NewGuid()) with
        {
            Result = new ExamImportObjectStorageReference(
                Key: $"imports/{job.JobId}/result.json",
                Bucket: "artifact-bucket",
                ContentType: "text/plain")
        };

        var act = () => _service.HandleCompletedEventAsync(invalidEvent);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*invalid artifact references*");
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleCompletedEvent_UnknownJob_RecordsEventWithoutBusinessUpdate()
    {
        var job = CreateJob(ExamImportStatus.Processing, progress: 80, stage: "validating");
        var eventId = Guid.NewGuid();
        _processedEventRepositoryMock
            .Setup(repository => repository.HasBeenProcessedAsync(
                eventId.ToString(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(
                job.JobId,
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExamImportJob?)null);

        await _service.HandleCompletedEventAsync(CreateCompletedEvent(job, eventId));

        _jobRepositoryMock.Verify(repository => repository.Update(It.IsAny<ExamImportJob>()), Times.Never);
        VerifyProcessedEvent(eventId, job.JobId, "COMPLETED");
        VerifyCommittedOnce();
    }

    private void SetupUnprocessedJob(ExamImportJob job, Guid eventId)
    {
        _processedEventRepositoryMock
            .Setup(repository => repository.HasBeenProcessedAsync(
                eventId.ToString(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(
                job.JobId,
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
    }

    private void VerifyProcessedEvent(Guid eventId, Guid jobId, string eventType)
    {
        _processedEventRepositoryMock.Verify(repository => repository.AddAsync(
            It.Is<ProcessedEvent>(processedEvent =>
                processedEvent.EventId == eventId.ToString() &&
                processedEvent.JobId == jobId &&
                processedEvent.EventType == eventType),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private void VerifyCommittedOnce()
    {
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.SaveChangesAsync(
            It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(transaction => transaction.CommitAsync(
            It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(transaction => transaction.RollbackAsync(
            It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ExamImportJob CreateJob(
        ExamImportStatus status,
        int progress,
        string stage)
    {
        var jobId = Guid.NewGuid();
        return new ExamImportJob
        {
            JobId = jobId,
            DocumentId = Guid.NewGuid(),
            TeacherId = Guid.NewGuid(),
            ExamName = "Đề thi Toán",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "exam.pdf",
            OriginalBucket = "source-bucket",
            OriginalKey = $"imports/{jobId}/original/source.pdf",
            Status = status,
            Progress = progress,
            CurrentStage = stage
        };
    }

    private static ExamImportProgressEvent CreateProgressEvent(
        ExamImportJob job,
        Guid eventId,
        string stage,
        int? progressPercent)
        => new(
            SchemaVersion: ExamImportAiContract.SchemaVersion,
            EventId: eventId,
            JobId: job.JobId,
            CorrelationId: job.JobId.ToString(),
            DocumentId: job.DocumentId,
            OccurredAt: OccurredAtUtc,
            Stage: stage,
            ProgressPercent: progressPercent);

    private static ExamImportCompletedEvent CreateCompletedEvent(
        ExamImportJob job,
        Guid eventId,
        ExamImportObjectStorageReference? preview = null,
        ExamImportObjectStorageReference? result = null)
        => new(
            SchemaVersion: ExamImportAiContract.SchemaVersion,
            EventId: eventId,
            JobId: job.JobId,
            CorrelationId: job.JobId.ToString(),
            DocumentId: job.DocumentId,
            OccurredAt: OccurredAtUtc,
            Status: "reviewRequired",
            Result: result ?? new ExamImportObjectStorageReference(
                Key: $"imports/{job.JobId}/result.json",
                Bucket: "artifact-bucket",
                ContentType: "application/json"),
            Preview: preview ?? new ExamImportObjectStorageReference(
                Key: $"imports/{job.JobId}/preview.pdf",
                Bucket: "artifact-bucket",
                ContentType: "application/pdf"),
            IssueSummary: new ExamImportIssueSummary(0, 1, 2, 0));

    private static ExamImportFailedEvent CreateFailedEvent(
        ExamImportJob job,
        Guid eventId,
        string errorCode = "AI_OCR_ERROR",
        string errorMessage = "OCR failed")
        => new(
            SchemaVersion: ExamImportAiContract.SchemaVersion,
            EventId: eventId,
            JobId: job.JobId,
            CorrelationId: job.JobId.ToString(),
            DocumentId: job.DocumentId,
            OccurredAt: OccurredAtUtc,
            Status: "failed",
            ErrorCode: errorCode,
            ErrorMessage: errorMessage,
            Retryable: false);

    private static string StatusStage(ExamImportStatus status)
        => status switch
        {
            ExamImportStatus.ReviewRequired => "reviewRequired",
            ExamImportStatus.Verified => "verified",
            ExamImportStatus.Published => "published",
            ExamImportStatus.Failed => "failed",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
        };
}
